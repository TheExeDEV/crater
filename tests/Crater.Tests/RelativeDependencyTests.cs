using System.Text.Json.Nodes;
using Crater.Core;
using Crater.Models;
using CraterProject = Crater.Core.Project;

namespace Crater.Tests;

[Collection("crater process")]
public sealed class RelativeDependencyTests : IDisposable
{
	readonly string root = Path.Combine(Path.GetTempPath(), $"crater-relative-test-{Guid.NewGuid():N}");
	readonly string previousDirectory = Environment.CurrentDirectory;

	public RelativeDependencyTests()
	{
		Directory.CreateDirectory(Path.Combine(root, "registry"));
		Environment.SetEnvironmentVariable("CRATER_CACHE", Path.Combine(root, "cache"));
		Environment.SetEnvironmentVariable("NO_COLOR", "1");
	}

	public void Dispose()
	{
		Environment.CurrentDirectory = previousDirectory;
		Directory.Delete(root, recursive: true);
	}

	int Crater(string directory, params string[] arguments)
	{
		Environment.CurrentDirectory = directory;

		return Program.Main(arguments).GetAwaiter().GetResult();
	}

	string Package(string name, string[] dependencies, Dictionary<string, string> files, Action<JsonObject>? edit = null, string version = "1.0.0")
	{
		string directory = Path.Combine(root, $"{name.Replace('/', '_')}-{version}");
		Directory.CreateDirectory(directory);

		Assert.Equal(0, Crater(directory, "init", "--name", name, "-y"));

		string manifestPath = Path.Combine(directory, "crater.json");
		JsonObject manifest = JsonNode.Parse(File.ReadAllText(manifestPath))!.AsObject();

		manifest["version"] = version;
		manifest["registry"] = "../registry";
		manifest["path_to_main"] = "init.luau";
		manifest["import_client"] = new JsonArray(dependencies.Select(item => (JsonNode)item).ToArray());
		edit?.Invoke(manifest);
		File.WriteAllText(manifestPath, manifest.ToJsonString());

		foreach ((string path, string content) in files)
		{
			string file = Path.Combine(directory, path);
			Directory.CreateDirectory(Path.GetDirectoryName(file)!);
			File.WriteAllText(file, content);
		}

		return directory;
	}

	static void SetRelative(JsonObject manifest, string folder, params string[] dependencies)
	{
		manifest["relative"] = folder;
		manifest["import_relative"] = new JsonArray(dependencies.Select(item => (JsonNode)item).ToArray());
	}

	[Fact]
	public void InstallsRelativeDependenciesNextToTheCodeFolder()
	{
		Assert.Equal(0, Crater(Package("t/dep", [], new() { ["init.luau"] = "return \"dep\"\n" }), "publish", "-y"));

		Assert.Equal(0, Crater(Package("t/lib", [], new()
		{
			["src/init.luau"] = "return require(script.Parent.Parent.dep)\n",
		}, manifest =>
		{
			manifest["path_to_main"] = "src/init.luau";
			SetRelative(manifest, "src", "t/dep^1");
		}), "publish", "-y"));

		string game = Package("t/game", ["t/lib^1"], new() { ["init.luau"] = "return nil\n" });

		Assert.Equal(0, Crater(game, "install", "-y"));

		string packages = Path.Combine(game, "Packages");

		Assert.True(File.Exists(Path.Combine(packages, "lib", "src", "init.luau")));
		Assert.True(File.Exists(Path.Combine(packages, "lib", "init.luau")));
		Assert.True(File.Exists(Path.Combine(packages, "lib", "dep", "init.luau")));
		Assert.Contains("dep", File.ReadAllText(Path.Combine(packages, "lib", "dep", "init.luau")));
		Assert.False(Directory.Exists(Path.Combine(packages, "dep")));
		Assert.Equal(0, Crater(game, "doctor"));
	}

	[Fact]
	public void CopiesTransitiveDependenciesOfRelativePackages()
	{
		Assert.Equal(0, Crater(Package("t/helper", [], new() { ["init.luau"] = "return \"helper\"\n" }), "publish", "-y"));
		Assert.Equal(0, Crater(Package("t/dep", ["t/helper^1"], new() { ["init.luau"] = "return \"dep\"\n" }), "publish", "-y"));

		Assert.Equal(0, Crater(Package("t/lib", [], new()
		{
			["src/init.luau"] = "return require(script.Parent.Parent.dep)\n",
		}, manifest =>
		{
			manifest["path_to_main"] = "src/init.luau";
			SetRelative(manifest, "src", "t/dep^1");
		}), "publish", "-y"));

		string game = Package("t/game", ["t/lib^1"], new() { ["init.luau"] = "return nil\n" });

		Assert.Equal(0, Crater(game, "install", "-y"));

		string packages = Path.Combine(game, "Packages");

		Assert.True(File.Exists(Path.Combine(packages, "lib", "dep", "init.luau")));
		Assert.True(File.Exists(Path.Combine(packages, "lib", "helper", "init.luau")));
		Assert.False(Directory.Exists(Path.Combine(packages, "helper")));
	}

	[Fact]
	public void NestedRelativeDependenciesStayInsideTheirOwner()
	{
		Assert.Equal(0, Crater(Package("t/inner", [], new() { ["init.luau"] = "return \"inner\"\n" }), "publish", "-y"));

		Assert.Equal(0, Crater(Package("t/dep", [], new()
		{
			["src/init.luau"] = "return require(script.Parent.Parent.inner)\n",
		}, manifest =>
		{
			manifest["path_to_main"] = "src/init.luau";
			SetRelative(manifest, "src", "t/inner^1");
		}), "publish", "-y"));

		Assert.Equal(0, Crater(Package("t/lib", [], new()
		{
			["src/init.luau"] = "return require(script.Parent.Parent.dep)\n",
		}, manifest =>
		{
			manifest["path_to_main"] = "src/init.luau";
			SetRelative(manifest, "src", "t/dep^1");
		}), "publish", "-y"));

		string game = Package("t/game", ["t/lib^1"], new() { ["init.luau"] = "return nil\n" });

		Assert.Equal(0, Crater(game, "install", "-y"));

		string packages = Path.Combine(game, "Packages");

		Assert.True(File.Exists(Path.Combine(packages, "lib", "dep", "init.luau")));
		Assert.True(File.Exists(Path.Combine(packages, "lib", "dep", "inner", "init.luau")));
		Assert.False(Directory.Exists(Path.Combine(packages, "dep")));
	}

	[Fact]
	public void RemovingOneOwnerKeepsCopiesNeededByAnother()
	{
		Assert.Equal(0, Crater(Package("t/dep", [], new() { ["init.luau"] = "return \"dep\"\n" }), "publish", "-y"));

		Assert.Equal(0, Crater(Package("t/a", [], new()
		{
			["src/init.luau"] = "return require(script.Parent.Parent.dep)\n",
		}, manifest =>
		{
			manifest["path_to_main"] = "src/init.luau";
			SetRelative(manifest, "src", "t/dep^1");
		}), "publish", "-y"));

		Assert.Equal(0, Crater(Package("t/b", [], new()
		{
			["src/init.luau"] = "return require(script.Parent.Parent.dep)\n",
		}, manifest =>
		{
			manifest["path_to_main"] = "src/init.luau";
			SetRelative(manifest, "src", "t/dep^1");
		}), "publish", "-y"));

		string game = Package("t/game", ["t/a^1", "t/b^1"], new() { ["init.luau"] = "return nil\n" });

		Assert.Equal(0, Crater(game, "install", "-y"));

		string packages = Path.Combine(game, "Packages");

		Assert.True(Directory.Exists(Path.Combine(packages, "a", "dep")));
		Assert.True(Directory.Exists(Path.Combine(packages, "b", "dep")));

		Assert.Equal(0, Crater(game, "remove", "b", "-y"));

		Assert.True(Directory.Exists(Path.Combine(packages, "a", "dep")));
		Assert.False(Directory.Exists(Path.Combine(packages, "b")));

		Assert.Equal(0, Crater(game, "remove", "a", "-y"));

		Assert.False(Directory.Exists(Path.Combine(packages, "a")));
		Assert.False(Directory.Exists(Path.Combine(packages, "a", "dep")));
	}

	[Fact]
	public void PublishAlsoInSendsThePackageToAdditionalRegistries()
	{
		Directory.CreateDirectory(Path.Combine(root, "registry2"));

		string package = Package("t/dep", [], new() { ["init.luau"] = "return \"dep\"\n" }, manifest =>
			manifest["publish_also_in"] = new JsonArray("../registry2"));

		Assert.Equal(0, Crater(package, "publish", "-y"));

		Assert.True(File.Exists(Path.Combine(root, "registry", "t", "dep", "index.json")));
		Assert.True(File.Exists(Path.Combine(root, "registry2", "t", "dep", "index.json")));
	}

	[Fact]
	public void PublishAlsoInSkipsVersionsAnExtraRegistryAlreadyHas()
	{
		Directory.CreateDirectory(Path.Combine(root, "registry2"));

		string package = Package("t/dep", [], new() { ["init.luau"] = "return \"dep\"\n" }, manifest =>
			manifest["registry"] = "../registry2");

		Assert.Equal(0, Crater(package, "publish", "-y"));

		JsonObject manifest = JsonNode.Parse(File.ReadAllText(Path.Combine(package, "crater.json")))!.AsObject();
		manifest["registry"] = "../registry";
		manifest["publish_also_in"] = new JsonArray("../registry2");
		File.WriteAllText(Path.Combine(package, "crater.json"), manifest.ToJsonString());

		Assert.Equal(0, Crater(package, "publish", "-y"));
		Assert.True(File.Exists(Path.Combine(root, "registry", "t", "dep", "index.json")));
	}

	[Fact]
	public void AddRelativeWritesTheManifestFields()
	{
		Assert.Equal(0, Crater(Package("t/dep", [], new() { ["init.luau"] = "return \"dep\"\n" }), "publish", "-y"));

		string game = Package("t/game", [], new() { ["init.luau"] = "return nil\n" });

		Assert.Equal(0, Crater(game, "add", "t/dep^1", "--relative=src", "-y"));

		JsonObject manifest = JsonNode.Parse(File.ReadAllText(Path.Combine(game, "crater.json")))!.AsObject();

		Assert.Equal("src", manifest["relative"]!.GetValue<string>());
		Assert.Contains("t/dep^1", manifest["import_relative"]!.AsArray().Select(item => item!.GetValue<string>()));
	}

	[Fact]
	public void RootRelativeDependenciesAreInstalledForTheProjectItself()
	{
		Assert.Equal(0, Crater(Package("t/dep", [], new() { ["init.luau"] = "return \"dep\"\n" }), "publish", "-y"));

		string game = Package("t/game", [], new() { ["src/init.luau"] = "return require(script.Parent.Parent.dep)\n" }, manifest =>
		{
			manifest["path_to_main"] = "src/init.luau";
			SetRelative(manifest, "src", "t/dep^1");
		});

		Assert.Equal(0, Crater(game, "install", "-y"));

		Assert.True(File.Exists(Path.Combine(game, "dep", "init.luau")));
		Assert.False(Directory.Exists(Path.Combine(game, "Packages", "dep")));
		Assert.Contains("dep/", File.ReadAllText(Path.Combine(game, ".gitignore")));
		Assert.Contains("dep/", File.ReadAllText(Path.Combine(game, ".craterignore")));
		Assert.Equal(0, Crater(game, "doctor"));

		Dictionary<string, string> marker = PackageLayout.ReadMarker(Path.Combine(game, "Packages"));
		Assert.Contains(marker.Values, value => value == "../dep");

		File.Delete(Path.Combine(game, ".gitignore"));
		File.Delete(Path.Combine(game, ".craterignore"));

		Assert.Equal(0, Crater(game, "install", "-y"));
		Assert.Equal(marker, PackageLayout.ReadMarker(Path.Combine(game, "Packages")));
		Assert.Contains("dep/", File.ReadAllText(Path.Combine(game, ".gitignore")));
		Assert.Contains("dep/", File.ReadAllText(Path.Combine(game, ".craterignore")));

		Assert.Equal(0, Crater(game, "remove", "t/dep", "--relative", "-y"));
		Assert.False(Directory.Exists(Path.Combine(game, "dep")));
	}

	[Fact]
	public void RootRelativeDependenciesWithANestedCodeFolderStayNextToIt()
	{
		Assert.Equal(0, Crater(Package("t/dep", [], new() { ["init.luau"] = "return \"dep\"\n" }), "publish", "-y"));

		string game = Package("t/game", [], new() { ["src/lib/init.luau"] = "return require(script.Parent.Parent.dep)\n" }, manifest =>
		{
			manifest["path_to_main"] = "src/lib/init.luau";
			SetRelative(manifest, "src/lib", "t/dep^1");
		});

		Assert.Equal(0, Crater(game, "install", "-y"));

		Assert.True(File.Exists(Path.Combine(game, "src", "dep", "init.luau")));
		Assert.False(Directory.Exists(Path.Combine(game, "dep")));
		Assert.Contains("src/dep/", File.ReadAllText(Path.Combine(game, ".gitignore")));
		Assert.Contains("src/dep/", File.ReadAllText(Path.Combine(game, ".craterignore")));
		Assert.Equal(0, Crater(game, "doctor"));
	}

	[Fact]
	public void RootRelativeDependenciesWithoutACodeFolderStayAtTheProjectRoot()
	{
		Assert.Equal(0, Crater(Package("t/dep", [], new() { ["init.luau"] = "return \"dep\"\n" }), "publish", "-y"));

		string game = Package("t/game", [], new() { ["init.luau"] = "return require(script.Parent.Parent.dep)\n" }, manifest =>
			SetRelative(manifest, "", "t/dep^1"));

		Assert.Equal(0, Crater(game, "install", "-y"));

		Assert.True(File.Exists(Path.Combine(game, "dep", "init.luau")));
		Assert.Contains("dep/", File.ReadAllText(Path.Combine(game, ".gitignore")));
		Assert.Contains("dep/", File.ReadAllText(Path.Combine(game, ".craterignore")));
	}

	[Fact]
	public void RelativePathCanPointAtANestedCodeFolder()
	{
		Assert.Equal(0, Crater(Package("t/dep", [], new() { ["init.luau"] = "return \"dep\"\n" }), "publish", "-y"));

		Assert.Equal(0, Crater(Package("t/lib", [], new()
		{
			["src/lib/init.luau"] = "return require(script.Parent.Parent.dep)\n",
		}, manifest =>
		{
			manifest["path_to_main"] = "src/lib/init.luau";
			SetRelative(manifest, "src/lib", "t/dep^1");
		}), "publish", "-y"));

		string game = Package("t/game", ["t/lib^1"], new() { ["init.luau"] = "return nil\n" });

		Assert.Equal(0, Crater(game, "install", "-y"));

		string packages = Path.Combine(game, "Packages");

		Assert.True(File.Exists(Path.Combine(packages, "lib", "src", "lib", "init.luau")));
		Assert.True(File.Exists(Path.Combine(packages, "lib", "src", "dep", "init.luau")));
	}

	[Fact]
	public void RelativeDependenciesFollowRojoProjectLifting()
	{
		Assert.Equal(0, Crater(Package("t/dep", [], new() { ["init.luau"] = "return \"dep\"\n" }), "publish", "-y"));

		Assert.Equal(0, Crater(Package("t/lib", [], new()
		{
			["default.project.json"] = """{"name":"lib","tree":{"$path":"src"}}""",
			["src/alpha/beta/init.luau"] = "return require(\"../dep\")\n",
			["src/alpha/gamma/init.luau"] = "return require(\"../dep\")\n",
		}, manifest =>
		{
			manifest["path_to_main"] = "";
			SetRelative(manifest, "src/alpha/beta", "t/dep^1");
		}), "publish", "-y"));

		string game = Package("t/game", ["t/lib^1"], new() { ["init.luau"] = "return nil\n" });

		Assert.Equal(0, Crater(game, "install", "-y"));

		string packages = Path.Combine(game, "Packages");

		Assert.True(File.Exists(Path.Combine(packages, "lib", "alpha", "beta", "init.luau")));
		Assert.True(File.Exists(Path.Combine(packages, "lib", "alpha", "gamma", "init.luau")));
		Assert.True(File.Exists(Path.Combine(packages, "lib", "alpha", "dep", "init.luau")));
		Assert.False(Directory.Exists(Path.Combine(packages, "lib", "src")));
		Assert.Equal(0, Crater(game, "doctor"));
	}

	[Fact]
	public void RelativeDependenciesAtTheRootOfALiftedFolderStayAtThePackageRoot()
	{
		Assert.Equal(0, Crater(Package("t/dep", [], new() { ["init.luau"] = "return \"dep\"\n" }), "publish", "-y"));

		Assert.Equal(0, Crater(Package("t/lib", [], new()
		{
			["default.project.json"] = """{"name":"lib","tree":{"$path":"src"}}""",
			["src/alpha/beta/init.luau"] = "return require(\"../dep\")\n",
		}, manifest =>
		{
			manifest["path_to_main"] = "";
			SetRelative(manifest, "src/alpha", "t/dep^1");
		}), "publish", "-y"));

		string game = Package("t/game", ["t/lib^1"], new() { ["init.luau"] = "return nil\n" });

		Assert.Equal(0, Crater(game, "install", "-y"));

		string packages = Path.Combine(game, "Packages");

		Assert.True(File.Exists(Path.Combine(packages, "lib", "alpha", "beta", "init.luau")));
		Assert.True(File.Exists(Path.Combine(packages, "lib", "dep", "init.luau")));
		Assert.False(Directory.Exists(Path.Combine(packages, "lib", "alpha", "dep")));
		Assert.Equal(0, Crater(game, "doctor"));
	}

	[Fact]
	public void EmptyRelativeInstallsDependencyNextToThePackage()
	{
		Assert.Equal(0, Crater(Package("t/dep", [], new() { ["init.luau"] = "return \"dep\"\n" }), "publish", "-y"));

		Assert.Equal(0, Crater(Package("t/lib", [], new()
		{
			["init.luau"] = "return require(script.Parent.Parent.dep)\n",
		}, manifest => SetRelative(manifest, "", "t/dep^1")), "publish", "-y"));

		string game = Package("t/game", ["t/lib^1"], new() { ["init.luau"] = "return nil\n" });

		Assert.Equal(0, Crater(game, "install", "-y"));

		string packages = Path.Combine(game, "Packages");

		Assert.True(File.Exists(Path.Combine(packages, "lib", "init.luau")));
		Assert.True(File.Exists(Path.Combine(packages, "dep", "init.luau")));
		Assert.False(Directory.Exists(Path.Combine(packages, "lib", "dep")));
		Assert.Equal(0, Crater(game, "doctor"));
	}

	[Fact]
	public void SrcRelativeInstallsDependencyInsideThePackage()
	{
		Assert.Equal(0, Crater(Package("t/dep", [], new() { ["init.luau"] = "return \"dep\"\n" }), "publish", "-y"));

		Assert.Equal(0, Crater(Package("t/lib", [], new()
		{
			["src/init.luau"] = "return require(script.Parent.Parent.dep)\n",
		}, manifest =>
		{
			manifest["path_to_main"] = "src/init.luau";
			SetRelative(manifest, "src", "t/dep^1");
		}), "publish", "-y"));

		string game = Package("t/game", ["t/lib^1"], new() { ["init.luau"] = "return nil\n" });

		Assert.Equal(0, Crater(game, "install", "-y"));

		string packages = Path.Combine(game, "Packages");

		Assert.True(File.Exists(Path.Combine(packages, "lib", "src", "init.luau")));
		Assert.True(File.Exists(Path.Combine(packages, "lib", "dep", "init.luau")));
		Assert.False(Directory.Exists(Path.Combine(packages, "dep")));
		Assert.Equal(0, Crater(game, "doctor"));
	}

	[Fact]
	public void RelativeDependencyAtThePackageRootReusesAnExistingCopy()
	{
		Assert.Equal(0, Crater(Package("t/dep", [], new() { ["init.luau"] = "return \"dep\"\n" }), "publish", "-y"));

		Assert.Equal(0, Crater(Package("t/lib", [], new()
		{
			["init.luau"] = "return require(script.Parent.Parent.dep)\n",
		}, manifest => SetRelative(manifest, "", "t/dep^1")), "publish", "-y"));

		string game = Package("t/game", ["t/dep^1", "t/lib^1"], new() { ["init.luau"] = "return nil\n" });

		Assert.Equal(0, Crater(game, "install", "-y"));

		string packages = Path.Combine(game, "Packages");

		Assert.True(File.Exists(Path.Combine(packages, "dep", "init.luau")));
		Assert.True(File.Exists(Path.Combine(packages, "lib", "init.luau")));
		Assert.False(Directory.Exists(Path.Combine(packages, "lib", "dep")));
		Assert.Equal(0, Crater(game, "doctor"));
	}

	[Fact]
	public void RelativeDependencyAtThePackageRootReportsVersionConflicts()
	{
		Assert.Equal(0, Crater(Package("t/dep", [], new() { ["init.luau"] = "return \"dep1\"\n" }, version: "1.0.0"), "publish", "-y"));
		Assert.Equal(0, Crater(Package("t/dep", [], new() { ["init.luau"] = "return \"dep2\"\n" }, version: "2.0.0"), "publish", "-y"));

		Assert.Equal(0, Crater(Package("t/lib", [], new()
		{
			["init.luau"] = "return require(script.Parent.Parent.dep)\n",
		}, manifest => SetRelative(manifest, "", "t/dep^2")), "publish", "-y"));

		string game = Package("t/game", ["t/dep^1", "t/lib^1"], new() { ["init.luau"] = "return nil\n" });

		Assert.NotEqual(0, Crater(game, "install", "-y"));
	}

	[Fact]
	public void DifferentOwnersCanUseDifferentVersionsOfARelativeDependency()
	{
		Assert.Equal(0, Crater(Package("t/dep", [], new() { ["init.luau"] = "return \"dep1\"\n" }, version: "1.0.0"), "publish", "-y"));
		Assert.Equal(0, Crater(Package("t/dep", [], new() { ["init.luau"] = "return \"dep2\"\n" }, version: "2.0.0"), "publish", "-y"));

		Assert.Equal(0, Crater(Package("t/a", [], new()
		{
			["src/init.luau"] = "return require(script.Parent.Parent.dep)\n",
		}, manifest =>
		{
			manifest["path_to_main"] = "src/init.luau";
			SetRelative(manifest, "src", "t/dep^1");
		}), "publish", "-y"));

		Assert.Equal(0, Crater(Package("t/b", [], new()
		{
			["src/init.luau"] = "return require(script.Parent.Parent.dep)\n",
		}, manifest =>
		{
			manifest["path_to_main"] = "src/init.luau";
			SetRelative(manifest, "src", "t/dep^2");
		}), "publish", "-y"));

		string game = Package("t/game", ["t/a^1", "t/b^1"], new() { ["init.luau"] = "return nil\n" });

		Assert.Equal(0, Crater(game, "install", "-y"));

		string packages = Path.Combine(game, "Packages");

		Assert.Contains("dep1", File.ReadAllText(Path.Combine(packages, "a", "dep", "init.luau")));
		Assert.Contains("dep2", File.ReadAllText(Path.Combine(packages, "b", "dep", "init.luau")));
		Assert.False(Directory.Exists(Path.Combine(packages, "dep")));
		Assert.Equal(0, Crater(game, "doctor"));
	}

	[Fact]
	public void UnchangedRelativeInstallDoesNotNeedTheRegistry()
	{
		Assert.Equal(0, Crater(Package("t/dep", [], new() { ["init.luau"] = "return \"dep\"\n" }), "publish", "-y"));

		foreach (string owner in new[] { "t/a", "t/b" })
		{
			Assert.Equal(0, Crater(Package(owner, [], new()
			{
				["src/init.luau"] = "return require(script.Parent.Parent.dep)\n",
			}, manifest =>
			{
				manifest["path_to_main"] = "src/init.luau";
				SetRelative(manifest, "src", "t/dep^1");
			}), "publish", "-y"));
		}

		string game = Package("t/game", ["t/a^1", "t/b^1"], new() { ["init.luau"] = "return nil\n" });

		Assert.Equal(0, Crater(game, "install", "-y"));

		string registry = Path.Combine(root, "registry");
		Directory.Move(registry, registry + "-away");

		Assert.Equal(0, Crater(game, "install", "-y"));
		Assert.True(InstallState.IsCurrent(CraterProject.Load(game), LockFile.Load(Path.Combine(game, LockFile.FileName))));
	}
}
