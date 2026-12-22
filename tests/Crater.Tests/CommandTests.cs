using System.Text.Json.Nodes;
using Crater.Commands;

namespace Crater.Tests;

[Collection("crater process")]
public sealed class CommandTests : IDisposable
{
	readonly string root = Path.Combine(Path.GetTempPath(), $"crater-command-test-{Guid.NewGuid():N}");
	readonly string previousDirectory = Environment.CurrentDirectory;

	public CommandTests()
	{
		Directory.CreateDirectory(root);
		Environment.SetEnvironmentVariable("CRATER_CACHE", Path.Combine(root, "cache"));
		Environment.SetEnvironmentVariable("NO_COLOR", "1");
	}

	public void Dispose()
	{
		Environment.CurrentDirectory = previousDirectory;
		Directory.Delete(root, recursive: true);
	}

	(int ExitCode, string Output) Crater(params string[] arguments)
	{
		TextWriter previous = Console.Out;
		StringWriter output = new();

		Environment.CurrentDirectory = root;
		Console.SetOut(output);

		try
		{
			return (Program.Main(arguments).GetAwaiter().GetResult(), output.ToString());
		}
		finally
		{
			Console.SetOut(previous);
		}
	}

	string[] Complete(params string[] arguments)
	{
		return Crater(["__complete", .. arguments]).Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
	}

	void Project(Action<JsonObject> edit)
	{
		Assert.Equal(0, Crater("init", "--name", "t/game", "-y").ExitCode);

		string path = Path.Combine(root, "crater.json");
		JsonObject manifest = JsonNode.Parse(File.ReadAllText(path))!.AsObject();

		edit(manifest);
		File.WriteAllText(path, manifest.ToJsonString());
	}

	[Fact]
	public void CompletesCommandsFlagsAndDependencies()
	{
		Project(manifest =>
		{
			manifest["import_client"] = new JsonArray("Promise:evaera/promise^4");
			manifest["scripts"] = new JsonObject { ["serve"] = "rojo serve" };
		});

		Assert.Equal(["info", "init", "install"], Complete("c:in"));
		Assert.Contains("--workspace", Complete("c:--", "install"));
		Assert.Equal(["Promise", "evaera/promise"], Complete("c:", "remove"));
		Assert.Equal(["Promise", "evaera/promise"], Complete("c:", "rm", "--dev"));
		Assert.Equal(["serve"], Complete("c:", "run"));
		Assert.Equal(["add", "install", "known", "list", "remove", "run"], Complete("c:", "tool"));
		Assert.Equal(["game", "library", "plugin", "skid"], Complete("c:", "init", "-t"));
		Assert.Equal(["interface", "package", "tool"], Complete("c:", "search", "--type"));
		Assert.Contains("--tag", Complete("c:--", "search"));
		Assert.Contains("--locked", Complete("c:--", "i"));
		Assert.Equal(0, Crater("ls").ExitCode);

		Directory.CreateDirectory(Path.Combine(root, "cache"));
		File.WriteAllText(Path.Combine(root, "cache", "tools.json"), "{\"tools\":{\"rojo\":{\"repository\":\"rojo-rbx/rojo\"}}}");
		Assert.Contains("rojo", Complete("c:ro", "tool", "add"));
		Assert.Empty(Complete("c:", "version"));
	}

	[Fact]
	public void InitWritesEveryField()
	{
		Assert.Equal(0, Crater("init", "--name", "t/game", "-y").ExitCode);

		JsonObject manifest = JsonNode.Parse(File.ReadAllText(Path.Combine(root, "crater.json")))!.AsObject();
		JsonObject settings = JsonNode.Parse(File.ReadAllText(Path.Combine(root, "crater.settings.json")))!.AsObject();

		foreach (string key in new[] { "$schema", "registries", "overrides", "workspace", "tools", "package_scripts", "package_files", "monorepository-elements", "interface", "realized_interfaces" })
		{
			Assert.True(manifest.ContainsKey(key), key);
		}

		Assert.False(manifest.ContainsKey("icon"));
		Assert.False(manifest.ContainsKey("block_package_scripts"));
		Assert.Equal("crater", manifest["registry"]!.GetValue<string>());
		Assert.True(settings.ContainsKey("link_style"));
		Assert.Equal("Packages", settings["client"]!["path"]!.GetValue<string>());
		Assert.False(settings.ContainsKey("import_client_path"));
		Assert.Equal(0, Crater("install", "-y").ExitCode);
	}

	[Fact]
	public void LabelsAndGroupsSurviveAdd()
	{
		Assert.Equal(0, Crater("init", "--name", "t/game", "-y").ExitCode);

		string path = Path.Combine(root, "crater.json");
		JsonObject manifest = JsonNode.Parse(File.ReadAllText(path))!.AsObject();

		manifest["scripts"] = new JsonObject { ["build"] = "rojo build" };
		global::Crater.Models.ManifestFile.Write(path, manifest);

		string text = File.ReadAllText(path);

		Assert.Contains("\n\n  \"import_client\": [],", text);
		Assert.DoesNotContain("//", text.Replace("https://", ""));
		Assert.Contains("\"scripts\": { \"build\": \"rojo build\" },", text);
		Assert.Equal(text.TrimEnd('\n'), global::Crater.Models.ManifestFile.Format(JsonNode.Parse(text)!.AsObject()));

		global::Crater.Models.Manifest parsed = global::Crater.Models.Manifest.Load(path);

		Assert.True(parsed.Extra is null || !parsed.Extra.Keys.Any(key => key.StartsWith("//")));
	}

	[Fact]
	public void MergedFieldsAndOldFieldsMeanTheSame()
	{
		global::Crater.Models.Manifest merged = global::Crater.Util.Json.Parse<global::Crater.Models.Manifest>(
			"{ \"registry\": [\"team\", \"wally\"], \"registries\": { \"team\": \"https://github.com/Studio/team\" }, \"package_scripts\": { \"block\": true, \"allow\": [\"a/b\"] }, \"package_files\": { \"exclude\": [\"tests/\"], \"allow\": [\"run.sh\"] } }", "test");
		global::Crater.Models.Manifest old = global::Crater.Util.Json.Parse<global::Crater.Models.Manifest>(
			"{ \"registry\": \"../registry\", \"block_package_scripts\": true, \"allow_scripts_from\": [\"a/b\"], \"exclude\": [\"tests/\"], \"allow_files\": [\"run.sh\"] }", "test");

		Assert.Equal(["https://github.com/Studio/team", "https://github.com/UpliftGames/wally-index"], merged.RegistryLocations);
		Assert.Equal(["../registry"], old.RegistryLocations);

		foreach (global::Crater.Models.Manifest manifest in new[] { merged, old })
		{
			Assert.True(manifest.ScriptsBlocked);
			Assert.Equal(["a/b"], manifest.ScriptsAllowedFrom);
			Assert.Equal(["tests/"], manifest.ExcludedFiles);
			Assert.Equal(["run.sh"], manifest.AllowedFiles);
		}
	}

	[Fact]
	public void SettingsReadNewAndOldNames()
	{
		Assert.Equal(0, Crater("init", "--name", "t/game", "-y").ExitCode);

		string path = Path.Combine(root, "crater.settings.json");

		File.WriteAllText(path, "{ \"client\": { \"path\": \"Shared/Packages\", \"alias\": \"Pkg\" }, \"develop\": \"Dev\", \"luaurc\": false, \"vscode_definitions\": false, \"confirm\": false }");

		global::Crater.Models.ProjectConfig config = global::Crater.Models.ProjectConfig.Load(root);

		Assert.Equal("Shared/Packages", config.TryFolderFor(global::Crater.Models.Realm.Client));
		Assert.Equal("Pkg", config.AliasFor(global::Crater.Models.Realm.Client, "Shared/Packages"));
		Assert.Equal("Dev", config.TryFolderFor(global::Crater.Models.Realm.Develop));
		Assert.False(config.OnInstallUpdateLuaurc);
		Assert.False(config.OnInstallUpdateVscodeLuauDefinitionFiles);
		Assert.False(config.OnInstallShouldIAskYourPermissionToDoAnyAction);

		File.WriteAllText(path, "{ \"import_client_path\": \"OldPackages\", \"luaurc_path\": \"src/.luaurc\", \"on_install_should_i_ask_your_permission_to_do_any_action\": false }");
		config = global::Crater.Models.ProjectConfig.Load(root);

		Assert.Equal("OldPackages", config.TryFolderFor(global::Crater.Models.Realm.Client));
		Assert.Equal("src/.luaurc", config.LuaurcPath);
		Assert.False(config.OnInstallShouldIAskYourPermissionToDoAnyAction);
	}

	[Fact]
	public void DeclareFileIsWrittenCheckedAndRepaired()
	{
		Assert.Equal(0, Crater("init", "--name", "t/game", "-y").ExitCode);

		string path = Path.Combine(root, ".crater-declare");
		JsonObject declared = JsonNode.Parse(File.ReadAllText(path))!.AsObject();

		Assert.Equal("crater.json", declared["path_to_package_info"]!.GetValue<string>());
		Assert.Equal("crater.settings.json", declared["path_to_crater_settings"]!.GetValue<string>());
		Assert.Equal(3, declared["api_version"]!.GetValue<int>());
		Assert.Equal(3, declared["features"]!["package_rules"]!.GetValue<int>());
		Assert.Equal("https://github.com/UpliftGames/wally-index", declared["registries"]!["wally"]!.GetValue<string>());
		Assert.False(declared["defaults"]!["package_scripts"]!["block"]!.GetValue<bool>());
		Assert.Matches(declared["dependency"]!["pattern"]!.GetValue<string>(), "Promise:wally#evaera/promise^4");

		if (OperatingSystem.IsWindows())
		{
			Assert.True(File.GetAttributes(path).HasFlag(FileAttributes.Hidden));
		}

		Assert.Null(global::Crater.Core.CraterDeclare.Problem(root));

		File.SetAttributes(path, FileAttributes.Normal);
		File.WriteAllText(path, "{\"path_to_crater_settings\": \"gone.json\", \"path_to_package_info\": \"crater.json\"}");
		Assert.Contains("gone.json", global::Crater.Core.CraterDeclare.Problem(root));

		Assert.Equal(0, Crater("list").ExitCode);
		Assert.Null(global::Crater.Core.CraterDeclare.Problem(root));

		File.Delete(path);
		Assert.Equal(0, Crater("list").ExitCode);
		Assert.True(File.Exists(path));

		declared = JsonNode.Parse(File.ReadAllText(path))!.AsObject();

		Assert.Equal("crater.lock", declared["path_to_lock_file"]!.GetValue<string>());
		Assert.Equal(1, declared["cli"]!["json_output"]!["outdated"]!.GetValue<int>());

		declared.Remove("cli");
		declared["features"]!.AsObject().Remove("registry_names");
		File.SetAttributes(path, FileAttributes.Normal);
		File.WriteAllText(path, declared.ToJsonString());

		(int exitCode, string output) = Crater("list");

		Assert.Equal(0, exitCode);
		Assert.DoesNotContain(".crater-declare", output);
		Assert.Null(global::Crater.Core.CraterDeclare.Problem(root));

		declared = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
		declared["registries"]!["wally"] = "https://example.com/elsewhere";
		File.SetAttributes(path, FileAttributes.Normal);
		File.WriteAllText(path, declared.ToJsonString());

		Assert.Contains("out of date. Fixed it.", Crater("list").Output);
	}

	[Fact]
	public void AliasRequiresSetUpDarklua()
	{
		Assert.Equal(0, Crater("init", "--name", "t/game", "--template", "game", "-y").ExitCode);
		Assert.Equal(0, Crater("install", "-y").ExitCode);
		Assert.False(File.Exists(Path.Combine(root, ".darklua.json")));

		Directory.CreateDirectory(Path.Combine(root, "src", "client"));
		File.WriteAllText(Path.Combine(root, "src", "client", "main.client.luau"), "local Promise = require(\"@Packages/promise\")\n");
		File.WriteAllText(Path.Combine(root, ".darklua.json"), "{ \"rules\": [\"remove_comments\", { \"rule\": \"convert_require\", \"current\": \"path\", \"target\": \"roblox\" }] }");

		Assert.Contains("crater run build", Crater("install", "-y").Output);

		JsonArray rules = JsonNode.Parse(File.ReadAllText(Path.Combine(root, ".darklua.json")))!["rules"]!.AsArray();
		JsonObject convert = rules[1]!.AsObject();

		Assert.Equal(2, rules.Count);
		Assert.Equal("remove_comments", rules[0]!.GetValue<string>());
		Assert.Equal("luau", convert["current"]!["name"]!.GetValue<string>());
		Assert.Equal("./Packages", convert["current"]!["aliases"]!["@Packages"]!.GetValue<string>());
		Assert.Equal("./sourcemap.json", convert["target"]!["rojo_sourcemap"]!.GetValue<string>());

		JsonObject build = JsonNode.Parse(File.ReadAllText(Path.Combine(root, "build.project.json")))!.AsObject();
		JsonObject storage = build["tree"]!["ReplicatedStorage"]!.AsObject();

		Assert.Equal("dist/src/shared", storage["Shared"]!["$path"]!.GetValue<string>());
		Assert.Equal("Packages", storage["Packages"]!["$path"]!["optional"]!.GetValue<string>());

		string script = JsonNode.Parse(File.ReadAllText(Path.Combine(root, "crater.json")))!["scripts"]!["build"]!.GetValue<string>();

		Assert.Contains("darklua process src dist/src --config .darklua.json", script);
		Assert.EndsWith("rojo build build.project.json --output build.rbxl", script);

		string gitignore = File.ReadAllText(Path.Combine(root, ".gitignore"));

		Assert.Contains("dist/", gitignore);
		Assert.Contains("build.project.json", gitignore);
		Assert.DoesNotContain("darklua", Crater("install", "-y").Output);

		JsonObject edited = JsonNode.Parse(File.ReadAllText(Path.Combine(root, ".darklua.json")))!.AsObject();

		edited["rules"]![1]!["current"]!["aliases"]!["@mine"] = "./src/mine";
		edited["rules"]![1]!["target"]!["indexing_style"] = "wait_for_child";
		File.WriteAllText(Path.Combine(root, ".darklua.json"), edited.ToJsonString());
		File.WriteAllText(Path.Combine(root, ".luaurc"), "{ \"aliases\": { \"shared\": \"src/shared\" } }");
		Assert.Equal(0, Crater("install", "-y").ExitCode);

		JsonObject merged = JsonNode.Parse(File.ReadAllText(Path.Combine(root, ".darklua.json")))!["rules"]![1]!.AsObject();

		Assert.Equal("./src/mine", merged["current"]!["aliases"]!["@mine"]!.GetValue<string>());
		Assert.Null(merged["current"]!["aliases"]!["@shared"]);
		Assert.Equal("./Packages", merged["current"]!["aliases"]!["@Packages"]!.GetValue<string>());
		Assert.True(merged["current"]!["use_luau_configuration"]!.GetValue<bool>());
		Assert.Equal("wait_for_child", merged["target"]!["indexing_style"]!.GetValue<string>());

		File.Delete(Path.Combine(root, ".darklua.json"));
		File.WriteAllText(Path.Combine(root, "crater.settings.json"), "{ \"darklua\": false }");
		Assert.Equal(0, Crater("install", "-y").ExitCode);
		Assert.False(File.Exists(Path.Combine(root, ".darklua.json")));
	}

	[Fact]
	public void DarkluaLeavesLuaurcAliasesToDarklua()
	{
		Assert.Equal(0, Crater("init", "--name", "t/game", "--template", "game", "-y").ExitCode);

		Directory.CreateDirectory(Path.Combine(root, "src", "client"));
		File.WriteAllText(Path.Combine(root, "src", "client", "main.client.luau"), "local Shared = require(\"@shared/Greeting\")\n");
		File.WriteAllText(Path.Combine(root, ".luaurc"), "{ \"aliases\": { \"shared\": \"src/shared\", \"Packages\": \"Packages\" } }");

		const string handWritten = """
			{
			  "rules": [
			    {
			      "rule": "convert_require",
			      "current": {
			        "name": "luau",
			        "use_luau_configuration": true,
			        "aliases": { "@shared": "./src/shared", "@Packages": "./Packages", "@stage": "./.build/stage" }
			      },
			      "target": { "name": "roblox", "rojo_sourcemap": ".build/sourcemap.json", "indexing_style": "wait_for_child" }
			    }
			  ]
			}
			""";

		File.WriteAllText(Path.Combine(root, ".darklua.json"), handWritten);
		Assert.Equal(0, Crater("install", "-y").ExitCode);

		JsonObject rule() => JsonNode.Parse(File.ReadAllText(Path.Combine(root, ".darklua.json")))!["rules"]![0]!.AsObject();
		JsonObject current = rule()["current"]!.AsObject();

		Assert.Null(current["aliases"]!["@shared"]);
		Assert.Null(current["aliases"]!["@Packages"]);
		Assert.Equal("./.build/stage", current["aliases"]!["@stage"]!.GetValue<string>());
		Assert.Equal(".build/sourcemap.json", rule()["target"]!["rojo_sourcemap"]!.GetValue<string>());
		Assert.DoesNotContain("darklua", Crater("install", "-y").Output);

		JsonObject disabled = JsonNode.Parse(File.ReadAllText(Path.Combine(root, ".darklua.json")))!.AsObject();

		disabled["rules"]![0]!["current"]!["use_luau_configuration"] = false;
		File.WriteAllText(Path.Combine(root, ".darklua.json"), disabled.ToJsonString());
		Assert.Equal(0, Crater("install", "-y").ExitCode);

		JsonObject copied = rule()["current"]!["aliases"]!.AsObject();

		Assert.Equal("./src/shared", copied["@shared"]!.GetValue<string>());
		Assert.Equal("./Packages", copied["@Packages"]!.GetValue<string>());
		Assert.Equal("./.build/stage", copied["@stage"]!.GetValue<string>());
	}

	[Fact]
	public void DarkluaCopiesAliasesOfACustomLuaurc()
	{
		Assert.Equal(0, Crater("init", "--name", "t/game", "--template", "game", "-y").ExitCode);

		Directory.CreateDirectory(Path.Combine(root, "src", "client"));
		File.WriteAllText(Path.Combine(root, "src", "client", "main.client.luau"), "local Shared = require(\"@shared/Greeting\")\n");
		File.WriteAllText(Path.Combine(root, "crater.settings.json"), "{ \"luaurc_path\": \"src/config.luaurc\" }");
		File.WriteAllText(Path.Combine(root, "src", "config.luaurc"), "{ \"aliases\": { \"shared\": \"shared\" } }");

		Assert.Equal(0, Crater("install", "-y").ExitCode);

		JsonObject current = JsonNode.Parse(File.ReadAllText(Path.Combine(root, ".darklua.json")))!["rules"]![0]!["current"]!.AsObject();

		Assert.Equal("./src/shared", current["aliases"]!["@shared"]!.GetValue<string>());
	}

	[Fact]
	public void AzulProjectsAreDetectedAndDeclared()
	{
		Project(manifest => manifest["import_server"] = new JsonArray());

		global::Crater.Core.Project project = global::Crater.Core.Project.Load(root);
		JsonObject declared() => JsonNode.Parse(File.ReadAllText(Path.Combine(root, ".crater-declare")))!["sync"]!.AsObject();

		Assert.False(global::Crater.Integrations.Azul.IsUsed(project));
		Assert.Equal(1, Crater("push").ExitCode);
		Assert.Equal("none", declared()["tool"]!.GetValue<string>());

		Directory.CreateDirectory(Path.Combine(root, "sync", "ServerScriptService"));
		Directory.CreateDirectory(Path.Combine(root, "sync", "ReplicatedStorage", "Packages"));
		Directory.CreateDirectory(Path.Combine(root, "Packages"));
		File.WriteAllText(Path.Combine(root, "sync", "ServerScriptService", "Main.server.luau"), "print(1)\n");
		File.WriteAllText(Path.Combine(root, "sync", "ReplicatedStorage", "Packages", "promise.luau"), "return {}\n");
		File.WriteAllText(Path.Combine(root, ".gitignore"), "Packages/\n");

		Assert.Equal(0, Crater("install", "-y").ExitCode);
		project = global::Crater.Core.Project.Load(root);

		Assert.True(global::Crater.Integrations.Azul.IsUsed(project));
		Assert.Equal([("Packages", "ReplicatedStorage.Packages")], global::Crater.Integrations.Azul.Pushes(project));
		Assert.Equal(["sync"], global::Crater.Core.ProjectSources.Folders(project));
		Assert.Equal(["Main.server.luau"], global::Crater.Core.ProjectSources.LuauFiles(project, ["sync"]).Select(Path.GetFileName));
		Assert.Contains("sync/ReplicatedStorage/Packages/", File.ReadAllText(Path.Combine(root, ".gitignore")));
		Assert.Equal("azul", declared()["tool"]!.GetValue<string>());
		Assert.Equal("ServerStorage.ServerPackages", declared()["packages"]!["ServerPackages"]!.GetValue<string>());
		Assert.Equal(3, JsonNode.Parse(File.ReadAllText(Path.Combine(root, ".crater-declare")))!["features"]!["sync"]!.GetValue<int>());

		File.WriteAllText(Path.Combine(root, "crater.settings.json"), "{ \"sync\": \"rojo\" }");
		Assert.False(global::Crater.Integrations.Azul.IsUsed(global::Crater.Core.Project.Load(root)));
		File.WriteAllText(Path.Combine(root, "crater.settings.json"), "{ \"sync\": \"studio\" }");
		Assert.Equal(1, Crater("list").ExitCode);
	}

	[Fact]
	public void DoctorFindsMissingLocalFoldersAndDefinitions()
	{
		Project(manifest => manifest["import_client"] = new JsonArray("Lib:t/lib@path:../missing-lib"));
		Directory.CreateDirectory(Path.Combine(root, ".vscode"));
		File.WriteAllText(Path.Combine(root, ".vscode", "settings.json"), "{ \"luau-lsp.types.definitionFiles\": [\"types/gone.d.luau\"] }");

		TextWriter previousError = Console.Error;
		StringWriter errors = new();
		(int exitCode, string output) result;

		Console.SetError(errors);

		try
		{
			result = Crater("doctor");
		}
		finally
		{
			Console.SetError(previousError);
		}

		Assert.Equal(1, result.exitCode);
		Assert.Contains("Local dependencies point to folders that do not exist: t/lib (../missing-lib)", errors.ToString());
		Assert.Contains("definition files that do not exist: types/gone.d.luau", result.output);

		string library = Path.Combine(Path.GetDirectoryName(root)!, "missing-lib");

		Directory.CreateDirectory(library);

		try
		{
			Assert.Contains("1 local dependency folder exists", Crater("doctor").Output);
		}
		finally
		{
			Directory.Delete(library, recursive: true);
		}
	}

	[Fact]
	public void AuditNeedsAnInstall()
	{
		Project(_ => { });
		Assert.Equal(0, Crater("audit", "--strict").ExitCode);

		Project(manifest => manifest["import_client"] = new JsonArray("Promise:evaera/promise^4"));

		Assert.Equal(1, Crater("audit").ExitCode);
	}

	[Fact]
	public void CompletionBlockIsReplacedNotAddedTwice()
	{
		string profile = Path.Combine(root, "profile.ps1");

		File.WriteAllText(profile, "Set-Alias g git\n");

		CompletionCommand.WriteBlock(profile, Crater("completion", "powershell").Output);
		CompletionCommand.WriteBlock(profile, Crater("completion", "powershell").Output);

		string text = File.ReadAllText(profile);

		Assert.StartsWith("Set-Alias g git", text);
		Assert.Single(text.Split("Register-ArgumentCompleter")[1..]);
		Assert.Equal(1, Crater("completion", "tcsh").ExitCode);
	}
}
