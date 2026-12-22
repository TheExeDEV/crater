using System.Text.Json.Nodes;
using Crater.Core;
using Crater.Models;
using Crater.Util;
using CraterProject = Crater.Core.Project;

namespace Crater.Tests;

[Collection("crater process")]
public sealed class SkidTests : IDisposable
{
	const string CallsFile = "calls.txt";

	readonly string root = Path.Combine(Path.GetTempPath(), $"crater-skid-test-{Guid.NewGuid():N}");
	readonly string previousDirectory = Environment.CurrentDirectory;
	readonly string? previousPath = Environment.GetEnvironmentVariable("PATH");

	public SkidTests()
	{
		Directory.CreateDirectory(Path.Combine(root, "registry"));
		Environment.SetEnvironmentVariable("CRATER_CACHE", Path.Combine(root, "cache"));
		Environment.SetEnvironmentVariable("NO_COLOR", "1");
	}

	public void Dispose()
	{
		Environment.CurrentDirectory = previousDirectory;
		Environment.SetEnvironmentVariable("PATH", previousPath);
		Directory.Delete(root, recursive: true);
	}

	int Crater(string directory, params string[] arguments) => Run(directory, arguments).ExitCode;

	static (int ExitCode, string Output) Run(string directory, params string[] arguments)
	{
		TextWriter previous = Console.Out;
		TextWriter previousError = Console.Error;
		StringWriter output = new();

		Environment.CurrentDirectory = directory;
		Console.SetOut(output);
		Console.SetError(output);

		try
		{
			return (Program.Main(arguments).GetAwaiter().GetResult(), output.ToString());
		}
		finally
		{
			Console.SetOut(previous);
			Console.SetError(previousError);
		}
	}

	string Folder(string name)
	{
		string directory = Path.Combine(root, name);

		Directory.CreateDirectory(directory);

		return directory;
	}

	string Package(string name, string version, string dependencies = "", string type = "package")
	{
		string shortName = name.Split('/')[1];
		string directory = Folder($"{shortName}-{version}");

		Write(directory, $"{shortName}.crater", $"""
			[package]
			name = "{name}"
			version = "{version}"
			type = "{type}"
			registry = "../registry"
			license = "MIT"
			publish = true

			[dependencies]
			{dependencies}
			""");
		Write(directory, "src/Main.skid", $"fn describe() -> str => \"{name} {version}\"\n");

		return directory;
	}

	void Publish(string name, string version, string dependencies = "")
	{
		(int exitCode, string output) = Run(Package(name, version, dependencies), "publish", "-y");

		Assert.True(exitCode == 0, output);
	}

	static void Write(string directory, string file, string text)
	{
		string path = Path.Combine(directory, file);

		Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		File.WriteAllText(path, text);
	}

	string Read(params string[] parts) => File.ReadAllText(Path.Combine([root, .. parts]));

	string FakeSkid(int exitCode = 0)
	{
		string directory = Folder("bin");
		string calls = Path.Combine(directory, CallsFile);

		File.Delete(calls);

		if (OperatingSystem.IsWindows())
		{
			File.WriteAllText(Path.Combine(directory, "skid.cmd"), $"@echo %*>>\"%~dp0{CallsFile}\"\r\n@exit /b {exitCode}\r\n");
		}
		else
		{
			string script = Path.Combine(directory, "skid");

			File.WriteAllText(script, $"#!/bin/sh\necho \"$@\" >> \"$(dirname \"$0\")/{CallsFile}\"\nexit {exitCode}\n");
			File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
		}

		Environment.SetEnvironmentVariable("PATH", directory + Path.PathSeparator + previousPath);

		return calls;
	}

	static string[] Calls(string file)
	{
		return File.Exists(file) ? File.ReadAllLines(file).Select(line => line.Replace("\"", "").Trim()).ToArray() : [];
	}

	[Fact]
	public void InitCreatesAProjectThatBuilds()
	{
		string calls = FakeSkid();
		string directory = Folder("web-app");

		Assert.Equal(0, Crater(directory, "init", "--name", "me/web-app", "--template", "skid"));
		Assert.False(File.Exists(Path.Combine(directory, "crater.json")));
		Assert.False(File.Exists(Path.Combine(directory, ProjectConfig.FileName)));

		Manifest manifest = Manifest.Load(Manifest.PathIn(directory));

		Assert.Equal("web-app.crater", manifest.File);
		Assert.Equal("me/web-app", manifest.Name);
		Assert.Equal("0.0.1", manifest.Version);
		Assert.Equal(0, Crater(directory, "build", "--release"));
		Assert.Equal([$"build {directory} --release"], Calls(calls));
		Assert.Equal(1, Crater(directory, "init", "--template", "skid"));
		Assert.Equal(1, Crater(directory, "init"));
	}

	[Fact]
	public void CratesBuildEveryProgramOfTheWorkspace()
	{
		string calls = FakeSkid();
		string directory = Folder("mono");
		string app = Path.Combine(directory, "crates", "app");

		Assert.Equal(0, Crater(directory, "init", "--name", "me/mono", "--template", "skid", "--crates"));
		Assert.Equal(0, Crater(directory, "build", "-y"));
		Assert.Equal([$"build {app}"], Calls(calls));
		Assert.Contains("path = \"../core\"", File.ReadAllText(Path.Combine(app, "SkidPackages", SkidFolder.MapFile)));

		(int exitCode, string output) = Run(directory, "build", "-p", "core");

		Assert.Equal(0, exitCode);
		Assert.Contains("me/core has no program", output);
		Assert.Equal(1, Crater(directory, "build", "-p", "missing"));
		Assert.Single(Calls(calls));
	}

	[Fact]
	public void BuildReturnsTheCodeOfTheCompiler()
	{
		FakeSkid(exitCode: 3);

		Assert.Equal(3, Crater(Package("me/game", "0.0.1", type: "exe"), "build"));
	}

	[Fact]
	public void BuildExplainsAMissingCompiler()
	{
		Environment.SetEnvironmentVariable("PATH", Folder("empty"));

		(int exitCode, string output) = Run(Package("me/game", "0.0.1", type: "exe"), "build");

		Assert.Equal(1, exitCode);
		Assert.Contains("skid is not installed or not on PATH", output);
	}

	[Fact]
	public void BuildRunsTheScriptOfALuauProject()
	{
		string directory = Folder("place");

		Assert.Equal(0, Crater(directory, "init", "--name", "t/place", "-y"));

		string path = Path.Combine(directory, "crater.json");
		JsonObject manifest = JsonNode.Parse(File.ReadAllText(path))!.AsObject();

		Assert.Equal(1, Crater(directory, "build"));
		manifest["scripts"] = new JsonObject { ["build"] = "exit 4" };
		File.WriteAllText(path, manifest.ToJsonString());
		Assert.Equal(4, Crater(directory, "build"));
	}

	[Fact]
	public void InstallsPackagesWithTheirDependencies()
	{
		Publish("skid/text", "1.0.0");
		Publish("skid/json-lite", "1.0.0", "text = \"skid/text^1\"");
		Publish("skid/json-lite", "1.1.0", "text = \"skid/text^1\"");

		string game = Package("me/game", "0.0.1", type: "exe");
		string packages = Path.Combine(game, "SkidPackages");

		Assert.Equal(0, Crater(game, "add", "skid/json-lite=1.0.0", "-y"));
		Assert.Contains("json_lite = \"skid/json-lite=1.0.0\"", Read("game-0.0.1", "game.crater"));
		Assert.Contains("json-lite 1.0.0", Read("game-0.0.1", "SkidPackages", "skid", "json-lite", "src", "Main.skid"));
		Assert.Equal(
			"version = 1\n\n[packages.\"skid/json-lite\"]\nversion = \"1.0.0\"\npath = \"SkidPackages/skid/json-lite\"\n" +
			"\n[packages.\"skid/text\"]\nversion = \"1.0.0\"\npath = \"SkidPackages/skid/text\"\n",
			File.ReadAllText(Path.Combine(packages, SkidFolder.MapFile)));

		Assert.Equal(0, Crater(game, "add", "skid/json-lite^1.1", "-y"));
		Assert.Contains("json-lite 1.1.0", Read("game-0.0.1", "SkidPackages", "skid", "json-lite", "src", "Main.skid"));

		Directory.Delete(Path.Combine(packages, "skid", "text"), recursive: true);
		Assert.Equal(0, Crater(game, "install", "--locked", "-y"));
		Assert.True(File.Exists(Path.Combine(packages, "skid", "text", "text.crater")));

		Assert.Equal(0, Crater(game, "remove", "json_lite", "-y"));
		Assert.False(Directory.Exists(packages));
	}

	[Fact]
	public void BuildInstallsMissingPackages()
	{
		string calls = FakeSkid();

		Publish("skid/text", "1.0.0");

		string game = Package("me/game", "0.0.1", "text = \"skid/text^1\"", type: "exe");

		Assert.Equal(0, Crater(game, "build", "-y"));
		Assert.True(File.Exists(Path.Combine(game, "SkidPackages", "skid", "text", "src", "Main.skid")));

		Directory.Delete(Path.Combine(root, "registry"), recursive: true);
		Assert.Equal(0, Crater(game, "build"));
		Assert.Equal(2, Calls(calls).Length);
	}

	[Fact]
	public void LocalPackagesStayInTheirFolders()
	{
		Package("me/near", "0.0.1");

		string game = Package("me/game", "0.0.1", "Near = \"me/near@path:../near-0.0.1\"", type: "exe");

		Assert.Equal(0, Crater(game, "install", "-y"));
		Assert.Contains("path = \"../near-0.0.1\"", Read("game-0.0.1", "SkidPackages", SkidFolder.MapFile));
		Assert.False(Directory.Exists(Path.Combine(game, "SkidPackages", "me")));
	}

	[Fact]
	public void KeepsFoldersItDidNotCreate()
	{
		Publish("skid/text", "1.0.0");

		string game = Package("me/game", "0.0.1", "text = \"skid/text^1\"", type: "exe");

		Write(game, "SkidPackages/mine.skid", "fn mine()\n{\n}\n");

		(int exitCode, string output) = Run(game, "install", "-y");

		Assert.Equal(1, exitCode);
		Assert.Contains("was not created by crater", output);
		Assert.True(File.Exists(Path.Combine(game, "SkidPackages", "mine.skid")));
	}

	[Fact]
	public void LanguagesDoNotMix()
	{
		Publish("skid/text", "1.0.0");

		string place = Folder("place");

		Assert.Equal(0, Crater(place, "init", "--name", "t/place", "--registry", "../registry", "-y"));
		Assert.Contains("SkidLang package", Run(place, "add", "skid/text^1", "-y").Output);

		string luau = Folder("luau");

		Assert.Equal(0, Crater(luau, "init", "--name", "t/luau", "--registry", "../registry", "-y"));
		Write(luau, "src/init.luau", "return {}\n");
		Assert.Equal(0, Crater(luau, "publish", "-y"));

		string game = Package("me/game", "0.0.1", type: "exe");

		Assert.Contains("Luau package", Run(game, "add", "t/luau", "-y").Output);
		Assert.Contains("one list of dependencies", Run(game, "add", "skid/text^1", "--server", "-y").Output);
	}

	[Fact]
	public void ProgramsAreNotDependencies()
	{
		Assert.Equal(0, Crater(Package("me/tool", "0.0.1", type: "exe"), "publish", "-y"));

		string game = Package("me/game", "0.0.1", type: "exe");

		Assert.Contains("builds a program", Run(game, "add", "me/tool", "-y").Output);
	}

	[Fact]
	public void PublishedPackagesPassTheRegistryCheck()
	{
		string directory = Package("skid/text", "0.0.9");

		Write(directory, "build/debug/Text.txt", "old build");
		Write(directory, "src/build/Rules.skid", "fn rule()\n{\n}\n");
		Assert.Equal(0, Crater(directory, "publish", "-y"));
		Assert.Contains("already published", Run(directory, "publish", "-y").Output);
		Assert.Equal(0, Crater(directory, "bump"));
		Assert.Contains("version = \"0.1.0\"", File.ReadAllText(Path.Combine(directory, "text.crater")));
		Assert.Equal(0, Crater(directory, "publish", "-y"));

		string registry = Path.Combine(root, "registry");
		string source = Path.Combine(registry, "skid", "text", "source");

		Assert.True(File.Exists(Path.Combine(source, "src", "build", "Rules.skid")));
		Assert.False(Directory.Exists(Path.Combine(source, "build")));
		Assert.Equal(0, Crater(registry, "registry", "check", registry));

		JsonNode catalog = JsonNode.Parse(Read("registry", "packages.json"))!;

		Assert.Equal(SkidOptions.Language, catalog["packages"]![0]!["language"]!.GetValue<string>());
	}

	[Fact]
	public void TheSiteShowsTheLanguageOfPackages()
	{
		string registry = Path.Combine(root, "registry");
		string site = Path.Combine(root, "site");

		Publish("skid/text", "0.0.1");
		Publish("skid/json", "0.0.1", "text = \"skid/text^0.0.1\"");
		Environment.SetEnvironmentVariable("CRATER_SITE_NO_EXTERNAL", "1");

		try
		{
			Assert.Equal(0, Crater(registry, "registry", "site", registry, "--output", site));
		}
		finally
		{
			Environment.SetEnvironmentVariable("CRATER_SITE_NO_EXTERNAL", null);
		}

		JsonNode popular = JsonNode.Parse(Read("site", "data", "popular.json"))!["packages"]![0]!;
		JsonNode package = JsonNode.Parse(Read("site", "data", "packages", "skid", "json.json"))!;

		Assert.Equal("skid/text", popular["name"]!.GetValue<string>());
		Assert.Equal(SkidOptions.Language, popular["language"]!.GetValue<string>());
		Assert.Equal("skid/text^0.0.1", package["versions"]![0]!["manifest"]!["import_skid"]![0]!.GetValue<string>());
	}

	[Fact]
	public void PublishNeedsPermissionInTheFile()
	{
		string directory = Folder("closed");

		Write(directory, "closed.crater", "[package]\nname = \"me/closed\"\nversion = \"0.0.1\"\ntype = \"package\"\nregistry = \"../registry\"\n");
		Assert.Contains("publish = true", Run(directory, "publish", "-y").Output);
	}

	[Fact]
	public void OneFolderHoldsOneProject()
	{
		string directory = Package("me/game", "0.0.1", type: "exe");

		File.WriteAllText(Path.Combine(directory, ".crater"), "{}");
		Assert.Equal("me/game", CraterProject.Load(directory).Manifest.Name);

		Write(directory, "other.crater", "[package]\nname = \"me/other\"\n");
		Assert.Contains("several project files", Assert.Throws<CraterException>(() => CraterProject.Load(directory)).Message);
	}

	[Fact]
	public void DoctorChecksTheCompilerAndUnknownSettings()
	{
		FakeSkid();

		string directory = Package("me/game", "0.0.1", type: "exe");

		File.AppendAllText(Path.Combine(directory, "game.crater"), "\n[build]\nwindow = true\n");

		(int exitCode, string output) = Run(directory, "doctor");

		Assert.Equal(0, exitCode);
		Assert.Contains("skid is installed", output);
		Assert.Contains("build.window", output);
	}
}
