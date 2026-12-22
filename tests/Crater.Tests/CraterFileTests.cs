using System.Text.Json.Nodes;
using Crater.Models;
using Crater.Util;

namespace Crater.Tests;

public sealed class CraterFileTests
{
	const string Source = "game.crater";

	const string Full = """
		# the game
		[package]
		name = "me/game"
		version = "0.0.9"
		type = "dll"
		entry = "Game"
		authors = [
			"me",
			"you", # and you
		]
		publish = true

		[build]
		output = "Game"
		windowed = true
		bounds_checks = false
		libraries = ["user32"]
		packages = "Vendor/Skid"

		[dependencies]
		json = "skid/json^1" # reads files
		Near = "me/near@path:../near"
		text = "wally#skid/text=1.0.0"

		[overrides]
		"skid/text" = "=1.0.0"

		[workspace]
		members = ["tools/*"]
		crates = true

		[scripts]
		serve = "echo \"hi\""

		[plugin.settings]
		level = 3
		""";

	static string MessageOf(Action action) => Assert.Throws<CraterException>(action).Message;

	[Fact]
	public void ReadsEverySection()
	{
		Manifest manifest = Manifest.Parse(Full, Source);

		manifest.ValidateCommon();

		Assert.True(manifest.IsSkid);
		Assert.Equal(Source, manifest.File);
		Assert.Equal("me/game", manifest.Name);
		Assert.Equal(["me", "you"], manifest.Authors);
		Assert.True(manifest.CanPublish);
		Assert.Equal("dll", manifest.Skid!.Type);
		Assert.Equal("Game", manifest.Skid.Entry);
		Assert.True(manifest.Skid.Windowed);
		Assert.False(manifest.Skid.BoundsChecks);
		Assert.Equal(["user32"], manifest.Skid.Libraries);
		Assert.Equal("Vendor/Skid", manifest.Skid.PackagesFolder);
		Assert.Equal(["skid/json^1", "Near:me/near@path:../near", "wally#skid/text=1.0.0"], manifest.DepsFor(Realm.Skid));
		Assert.Equal("skid/text=1.0.0", Assert.Single(manifest.ParseOverrides()).ToString());
		Assert.Equal(["tools/*", "crates/*"], manifest.Workspace);
		Assert.Equal("echo \"hi\"", manifest.Scripts!["serve"]);
		Assert.Equal(["plugin"], CraterFile.UnknownKeys(Full, Source));
	}

	[Theory]
	[InlineData("[package]\nname = game", "in quotes")]
	[InlineData("[package]\nname = 3", "must be text")]
	[InlineData("[package]\nname = \"a/b\"\nname = \"a/c\"", "set twice")]
	[InlineData("[package]\ntype = \"game\"", "expected exe, dll, driver, package")]
	[InlineData("[build]\npackages = \"../out\"", "inside the project")]
	[InlineData("[build]\nwindowed = \"yes\"", "true or false")]
	[InlineData("[dependencies]\njson-lite = \"skid/json-lite^1\"", "json_lite")]
	[InlineData("[dependencies]\njson = \"other:skid/json^1\"", "instead of an alias")]
	[InlineData("[workspace]\ncrates = 1", "true, false or a folder")]
	[InlineData("dependencies = \"skid/json\"", "must be a table")]
	public void ExplainsMistakes(string text, string expected)
	{
		Assert.Contains(expected, MessageOf(() => Manifest.Parse(text, Source).ValidateCommon()));
	}

	[Theory]
	[InlineData("crates = false", null)]
	[InlineData("crates = true", "crates/*")]
	[InlineData("crates = \"libs/\"", "libs/*")]
	public void CratesAddWorkspaceMembers(string setting, string? expected)
	{
		Manifest manifest = Manifest.Parse($"[workspace]\n{setting}\n", Source);

		Assert.Equal(expected, manifest.Workspace?.Single());
	}

	[Theory]
	[InlineData("\n")]
	[InlineData("\r\n")]
	public void EditsKeepCommentsAndOrder(string newLine)
	{
		string text = Full.ReplaceLineEndings(newLine);
		JsonObject manifest = CraterFile.ToJson(text, Source);

		manifest["import_skid"] = new JsonArray("skid/json^2", "wally#skid/text=1.0.0", "skid/csv^1");
		manifest["tools"] = new JsonObject { ["rojo"] = "rojo-rbx/rojo@7.4.4" };

		string updated = CraterFile.Update(text, manifest, Source);

		Assert.Equal(
			Full.ReplaceLineEndings(newLine)
				.Replace("json = \"skid/json^1\"", "json = \"skid/json^2\"")
				.Replace($"Near = \"me/near@path:../near\"{newLine}", "")
				.Replace($"text = \"wally#skid/text=1.0.0\"{newLine}", $"text = \"wally#skid/text=1.0.0\"{newLine}csv = \"skid/csv^1\"{newLine}")
				+ $"{newLine}{newLine}[tools]{newLine}rojo = \"rojo-rbx/rojo@7.4.4\"{newLine}",
			updated);
	}

	[Fact]
	public void SetsTheVersionOfThePackageOnly()
	{
		string text = "[package]\nversion = '0.0.9' # next\n\n[build]\noutput = \"version\"\n";

		Assert.Equal(text.Replace("'0.0.9'", "\"0.1.0\""), CraterFile.SetValue(text, CraterFile.PackageTable, CraterFile.VersionKey, "0.1.0"));
	}

	[Theory]
	[InlineData("\"C:\\\\libs\\\\a\"", "C:\\libs\\a")]
	[InlineData("\"\\u0041\\t\\U0001F600\"", "A\t\U0001F600")]
	[InlineData("'raw \\n # text'", "raw \\n # text")]
	public void ReadsTomlText(string value, string expected)
	{
		Assert.Equal(expected, Toml.Parse($"key = {value}", Source, strict: true)["key"]);
	}

	[Fact]
	public void QuotedTextSurvivesARoundTrip()
	{
		string text = "a \"b\" \\ c\tä";

		Assert.Equal(text, Toml.Parse($"key = {TomlText.Quote(text)}", Source, strict: true)["key"]);
	}
}
