using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Crater.Core;
using Crater.Models;
using Crater.Util;

namespace Crater.Integrations;

public static partial class Darklua
{
	public const string ConfigFile = ".darklua.json";
	public const string BuildProject = "build.project.json";
	public const string Output = "dist";
	public const string Sourcemap = "sourcemap.json";
	const string BuildScript = "build";
	const string LuauConfiguration = "use_luau_configuration";

	[GeneratedRegex(@"\brequire\s*\(?\s*[""'`]@[A-Za-z_]")]
	private static partial Regex AliasRequire();

	public static bool IsSetUp(Project project)
	{
		return File.Exists(Path.Combine(project.Directory, ConfigFile)) && File.Exists(Path.Combine(project.Directory, BuildProject));
	}

	public static bool UsesAliases(Project project)
	{
		return ProjectSources.LuauFiles(project, SourceFolders(project)).Any(file => AliasRequire().IsMatch(File.ReadAllText(file)));
	}

	public static List<string> SourceFolders(Project project)
	{
		return File.Exists(Path.Combine(project.Directory, ProjectSources.RojoProject))
			? ProjectSources.Folders(project).Where(folder => folder != "." && !folder.StartsWith(Output + "/", StringComparison.Ordinal)).ToList()
			: [];
	}

	public static List<string> Roots(Project project)
	{
		return SourceFolders(project).Select(folder => folder.Split('/')[0]).Distinct(StringComparer.Ordinal).ToList();
	}

	public static void Update(Project project, Prompter prompt)
	{
		if (!project.Config.Darklua || SourceFolders(project).Count == 0 || !UsesAliases(project))
		{
			return;
		}

		try
		{
			Apply(project, prompt);
		}
		catch (CraterException exception)
		{
			Out.Dim($"  darklua was not set up: {exception.Message}");
		}
	}

	static void Apply(Project project, Prompter prompt)
	{
		List<(string Path, string Text)> changes = [];

		AddChange(changes, project, ConfigFile, Json.Serialize(Config(project)));
		AddChange(changes, project, BuildProject, Json.Serialize(BuildProjectFor(project)));

		string manifestPath = Path.Combine(project.Directory, Manifest.FileName);
		JsonObject manifest = Json.ReadObject(manifestPath);
		bool addScript = manifest["scripts"] is not JsonObject scripts || !scripts.ContainsKey(BuildScript);
		string? gitignore = GitignoreWithBuild(project);

		if (changes.Count == 0 && !addScript && gitignore is null)
		{
			return;
		}

		List<string> names = changes.Select(change => change.Path).ToList();

		if (addScript)
		{
			names.Add($"the {Fmt.Cmd(BuildScript)} script");
		}

		if (!prompt.Confirm($"Your code requires through aliases, which Roblox cannot read. Set up darklua to turn them into instance paths ({string.Join(", ", names)})"))
		{
			return;
		}

		foreach ((string path, string text) in changes)
		{
			Json.WriteText(Path.Combine(project.Directory, path), text);
		}

		if (addScript)
		{
			if (manifest["scripts"] is not JsonObject existing)
			{
				existing = [];
				manifest["scripts"] = existing;
			}

			existing[BuildScript] = BuildCommand(project);
			ManifestFile.Write(manifestPath, manifest);
		}

		if (gitignore is not null)
		{
			File.WriteAllText(Path.Combine(project.Directory, ".gitignore"), gitignore);
		}

		Out.Dim($"  darklua: {Fmt.Cmd($"crater run {BuildScript}")} builds the place, {Fmt.Cmd("crater dev")} serves the converted code");

		if (project.Manifest.Tools?.ContainsKey("darklua") != true)
		{
			Out.Dim($"  pin darklua for everyone on the project with {Fmt.Cmd("crater tool add darklua")}");
		}
	}

	public static JsonObject Config(Project project)
	{
		string path = Path.Combine(project.Directory, ConfigFile);
		JsonObject config = File.Exists(path) ? Json.ReadObject(path) : [];

		if (config["rules"] is not JsonArray rules)
		{
			rules = [];
			config["rules"] = rules;
		}

		int index = rules.ToList().FindIndex(item => item is JsonObject existing && existing["rule"]?.GetValue<string>() == "convert_require");
		JsonObject rule = index >= 0 ? (JsonObject)rules[index]!.DeepClone() : new JsonObject { ["rule"] = "convert_require" };

		if (rule["current"] is not JsonObject current)
		{
			current = new JsonObject { ["name"] = "luau", [LuauConfiguration] = true };
			rule["current"] = current;
		}

		JsonObject aliases = current["aliases"] as JsonObject ?? [];
		bool readsLuaurc = ReadsLuaurc(project, current);
		Dictionary<string, string> luaurc = new(StringComparer.Ordinal);

		foreach ((string name, string target) in LuaurcAliases(project))
		{
			luaurc["@" + name] = target;
		}

		foreach ((string name, string target) in luaurc)
		{
			SetAlias(aliases, name, target, readsLuaurc);
		}

		foreach ((Realm _, string folder, string alias, bool vendor) in project.Config.AliasedFolders())
		{
			if (!vendor || Directory.Exists(project.Abs(folder)))
			{
				SetAlias(aliases, "@" + alias, "./" + folder, readsLuaurc && luaurc.ContainsKey("@" + alias));
			}
		}

		if (aliases.Count > 0)
		{
			current["aliases"] = aliases.DeepClone();
		}
		else
		{
			current.Remove("aliases");
		}

		if (rule["target"] is not JsonObject)
		{
			rule["target"] = new JsonObject { ["name"] = "roblox", ["rojo_sourcemap"] = "./" + Sourcemap, ["indexing_style"] = "find_first_child" };
		}

		if (index >= 0)
		{
			rules[index] = rule;
		}
		else
		{
			rules.Add(rule);
		}

		return config;
	}

	static void SetAlias(JsonObject aliases, string name, string target, bool inLuaurc)
	{
		if (!inLuaurc)
		{
			aliases[name] = target;
			return;
		}

		if (aliases[name] is JsonValue value && value.TryGetValue(out string? existing) && existing == target)
		{
			aliases.Remove(name);
		}
	}

	static bool ReadsLuaurc(Project project, JsonObject current)
	{
		if (current[LuauConfiguration] is JsonValue value && value.TryGetValue(out bool enabled) && !enabled)
		{
			return false;
		}

		string path = LuauRc.PathIn(project);

		if (Path.GetFileName(path) != LuauRc.FileName || !File.Exists(path))
		{
			return false;
		}

		string directory = Path.GetDirectoryName(path)!;

		return Roots(project).All(root =>
		{
			string relative = Path.GetRelativePath(directory, project.Abs(root));

			return !Path.IsPathRooted(relative) && !relative.StartsWith("..", StringComparison.Ordinal);
		});
	}

	static IEnumerable<(string Name, string Target)> LuaurcAliases(Project project)
	{
		string path = LuauRc.PathIn(project);
		JsonObject? aliases;

		try
		{
			aliases = Json.ReadObject(path)["aliases"] as JsonObject;
		}
		catch (CraterException)
		{
			yield break;
		}

		string directory = Path.GetDirectoryName(path)!;

		foreach ((string name, JsonNode? value) in aliases ?? [])
		{
			if (value is not JsonValue text || !text.TryGetValue(out string? target))
			{
				continue;
			}

			string relative = Path.GetRelativePath(project.Directory, Path.GetFullPath(Path.Combine(directory, target))).Replace('\\', '/');

			yield return (name.TrimStart('@'), relative.StartsWith("..") ? relative : "./" + relative);
		}
	}

	public static JsonObject BuildProjectFor(Project project)
	{
		JsonObject source = Json.ReadObject(Path.Combine(project.Directory, ProjectSources.RojoProject));
		HashSet<string> folders = SourceFolders(project).ToHashSet(StringComparer.OrdinalIgnoreCase);

		Redirect(source, folders);

		return source;
	}

	public static List<(string Executable, string[] Arguments)> WatchCommands(Project project, string darklua)
	{
		return Roots(project)
			.Select(root => (darklua, new[] { "process", root, $"{Output}/{root}", "--config", ConfigFile, "--watch" }))
			.ToList();
	}

	static string BuildCommand(Project project)
	{
		IEnumerable<string> steps = Roots(project)
			.Select(root => $"darklua process {root} {Output}/{root} --config {ConfigFile}")
			.Prepend($"rojo sourcemap {ProjectSources.RojoProject} --output {Sourcemap}")
			.Append($"rojo build {BuildProject} --output build.rbxl");

		return string.Join(" && ", steps);
	}

	static void Redirect(JsonNode? node, HashSet<string> folders)
	{
		if (node is not JsonObject element)
		{
			return;
		}

		foreach ((string key, JsonNode? value) in element.ToList())
		{
			if (key == "$path" && value is JsonValue path && path.TryGetValue(out string? text) && folders.Contains(text.Replace('\\', '/').TrimEnd('/')))
			{
				element[key] = $"{Output}/{text.Replace('\\', '/').TrimEnd('/')}";
			}
			else
			{
				Redirect(value, folders);
			}
		}
	}

	static void AddChange(List<(string Path, string Text)> changes, Project project, string name, string text)
	{
		string path = Path.Combine(project.Directory, name);

		if (!File.Exists(path) || Json.Serialize(Json.ReadObject(path)) != text)
		{
			changes.Add((name, text));
		}
	}

	static string? GitignoreWithBuild(Project project)
	{
		string path = Path.Combine(project.Directory, ".gitignore");

		if (!File.Exists(path))
		{
			return null;
		}

		string text = File.ReadAllText(path);
		List<string> lines = text.Replace("\r\n", "\n").Split('\n').Select(line => line.Trim()).ToList();
		List<string> missing = new[] { Output + "/", BuildProject }.Where(entry => !lines.Contains(entry) && !lines.Contains("/" + entry)).ToList();

		if (missing.Count == 0)
		{
			return null;
		}

		return text.TrimEnd('\r', '\n') + "\n" + string.Join("\n", missing) + "\n";
	}
}
