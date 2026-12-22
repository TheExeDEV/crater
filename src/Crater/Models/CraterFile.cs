using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Crater.Util;
using Crater.Versioning;

namespace Crater.Models;

public static partial class CraterFile
{
	public const string Extension = ".crater";
	public const string PackageTable = "package";
	public const string DependenciesTable = "dependencies";
	public const string OverridesTable = "overrides";
	public const string ToolsTable = "tools";
	public const string VersionKey = "version";

	const string WorkspaceTable = "workspace";
	const string MembersKey = "members";
	const string CratesKey = "crates";
	const string DefaultCratesFolder = "crates";
	const string SkidField = "skid";

	delegate JsonNode? Reader(object value);

	sealed record Field(string Table, string Key, string Target, Reader Read, string Expected, bool IsSkid = false);

	static readonly Field[] Fields =
	[
		new(PackageTable, "name", "name", ReadText, "text"),
		new(PackageTable, VersionKey, "version", ReadText, "text"),
		new(PackageTable, "description", "description", ReadText, "text"),
		new(PackageTable, "authors", "authors", ReadList, "a list"),
		new(PackageTable, "license", "license", ReadText, "text"),
		new(PackageTable, "keywords", "keywords", ReadList, "a list"),
		new(PackageTable, "repository", "repository", ReadText, "text"),
		new(PackageTable, "registry", "registry", ReadTextOrList, "text or a list"),
		new(PackageTable, "publish", "can_publish", ReadFlag, "true or false"),
		new(PackageTable, "icon", "icon", ReadText, "text"),
		new(PackageTable, "exclude", "exclude", ReadList, "a list"),
		new(PackageTable, "type", "type", ReadText, "text", IsSkid: true),
		new(PackageTable, "entry", "entry", ReadText, "text", IsSkid: true),
		new("build", "output", "output", ReadText, "text", IsSkid: true),
		new("build", "windowed", "windowed", ReadFlag, "true or false", IsSkid: true),
		new("build", "bounds_checks", "bounds_checks", ReadFlag, "true or false", IsSkid: true),
		new("build", "cpu", "cpu", ReadText, "text", IsSkid: true),
		new("build", "libraries", "libraries", ReadList, "a list", IsSkid: true),
		new("build", "packages", "packages", ReadText, "text", IsSkid: true),
		new(WorkspaceTable, MembersKey, "workspace", ReadList, "a list"),
	];

	static readonly string[] MapTables = ["scripts", ToolsTable, "registries"];

	[GeneratedRegex(@"^[A-Za-z][A-Za-z0-9_]*$")]
	private static partial Regex ImportNameRegex();

	public static bool IsName(string fileName)
	{
		return fileName.EndsWith(Extension, StringComparison.OrdinalIgnoreCase) && fileName.Length > Extension.Length;
	}

	public static List<string> FindIn(string directory)
	{
		return Directory.EnumerateFiles(directory, "*" + Extension, new EnumerationOptions { IgnoreInaccessible = true })
			.Where(path => IsName(Path.GetFileName(path)))
			.Order(StringComparer.Ordinal)
			.ToList();
	}

	public static Manifest Parse(string text, string source)
	{
		return Json.Parse<Manifest>(Json.Serialize(ToJson(text, source)), source);
	}

	public static JsonObject ToJson(string text, string source)
	{
		TomlTable root = Toml.Parse(text, source, strict: true);
		JsonObject skid = new();
		JsonObject manifest = new() { [SkidField] = skid };

		foreach (Field field in Fields)
		{
			if (TableIn(root, field.Table, source)?.TryGetValue(field.Key, out object? value) != true)
			{
				continue;
			}

			JsonNode read = field.Read(value!) ?? throw Wrong(field.Table, field.Key, field.Expected, source);

			(field.IsSkid ? skid : manifest)[field.Target] = read;
		}

		foreach (string table in MapTables)
		{
			if (TableIn(root, table, source) is TomlTable entries)
			{
				manifest[table] = new JsonObject(TextEntries(entries, table, source).Select(entry => KeyValuePair.Create(entry.Key, (JsonNode?)entry.Value)));
			}
		}

		manifest[Realm.Skid.ManifestField()] = Dependencies(root, source);
		manifest[OverridesTable] = Overrides(root, source);
		AddCrates(root, manifest, source);

		return manifest;
	}

	public static List<string> UnknownKeys(string text, string source)
	{
		TomlTable root = Toml.Parse(text, source, strict: true);
		HashSet<string> free = [.. MapTables, DependenciesTable, OverridesTable];
		ILookup<string, string> known = Fields
			.Select(field => (field.Table, field.Key))
			.Append((WorkspaceTable, CratesKey))
			.ToLookup(item => item.Item1, item => item.Item2);
		List<string> unknown = [];

		foreach ((string name, object value) in root)
		{
			if (free.Contains(name))
			{
				continue;
			}

			if (!known.Contains(name) || value is not TomlTable table)
			{
				unknown.Add(name);
				continue;
			}

			unknown.AddRange(table.Keys.Where(key => !known[name].Contains(key)).Select(key => $"{name}.{key}"));
		}

		return unknown;
	}

	public static string ImportName(DependencySpec spec)
	{
		string name = spec.LinkName.Replace('-', '_');

		return ImportNameRegex().IsMatch(name) ? name : "pkg_" + name;
	}

	public static DependencySpec WithImportName(DependencySpec spec)
	{
		string name = ImportName(spec);

		return spec.WithNames(name == spec.Name ? null : name, spec.RegistryName);
	}

	public static string Update(string text, JsonObject manifest, string source)
	{
		JsonObject current = ToJson(text, source);
		string field = Realm.Skid.ManifestField();
		Dictionary<string, string> imports = Imports(manifest[field]);
		Dictionary<string, string> tools = Texts(manifest[ToolsTable]);
		string updated = Edit(text, lines =>
		{
			ReplaceEntries(lines, DependenciesTable, Imports(current[field]), imports);
			ReplaceEntries(lines, ToolsTable, Texts(current[ToolsTable]), tools);
		});
		JsonObject written = ToJson(updated, source);

		if (!Same(Imports(written[field]), imports) || !Same(Texts(written[ToolsTable]), tools))
		{
			throw new CraterException($"Could not change {Fmt.File(source)}. Write each dependency on its own line: {Fmt.Cmd("json = \"skid/json^1.0.0\"")}.");
		}

		return updated;
	}

	public static string SetValue(string text, string table, string key, string value)
	{
		return Edit(text, lines => SetValue(lines, table, key, value));
	}

	static string Edit(string text, Action<List<string>> change)
	{
		List<string> lines = [.. text.ReplaceLineEndings("\n").Split('\n')];

		change(lines);

		return string.Join(text.Contains("\r\n") ? "\r\n" : "\n", lines);
	}

	static void SetValue(List<string> lines, string table, string key, string value)
	{
		string entry = $"{TomlText.Key(key)} = {TomlText.Quote(value)}";
		int header = HeaderOf(lines, table);

		if (header < 0)
		{
			while (lines.Count > 0 && lines[^1].Trim().Length == 0)
			{
				lines.RemoveAt(lines.Count - 1);
			}

			lines.AddRange(["", $"[{table}]", entry, ""]);
			return;
		}

		int line = LineOf(lines, header, key);

		if (line < 0)
		{
			lines.Insert(EndOf(lines, header), entry);
			return;
		}

		lines[line] = EntryLine().Replace(lines[line], match => match.Groups["head"].Value + TomlText.Quote(value) + match.Groups["rest"].Value);
	}

	static void RemoveValue(List<string> lines, string table, string key)
	{
		int header = HeaderOf(lines, table);
		int line = header < 0 ? -1 : LineOf(lines, header, key);

		if (line >= 0)
		{
			lines.RemoveAt(line);
		}
	}

	static void ReplaceEntries(List<string> lines, string table, Dictionary<string, string> current, Dictionary<string, string> wanted)
	{
		foreach (string key in current.Keys.Where(key => !wanted.ContainsKey(key)))
		{
			RemoveValue(lines, table, key);
		}

		foreach ((string key, string value) in wanted.Where(pair => current.GetValueOrDefault(pair.Key) != pair.Value))
		{
			SetValue(lines, table, key, value);
		}
	}

	static bool Same(Dictionary<string, string> left, Dictionary<string, string> right)
	{
		return left.Count == right.Count && left.All(pair => right.GetValueOrDefault(pair.Key) == pair.Value);
	}

	[GeneratedRegex("""^(?<head>\s*(?<key>"[^"]*"|'[^']*'|[A-Za-z0-9_\-]+)\s*=\s*)(?:"(?:[^"\\]|\\.)*"|'[^']*')(?<rest>.*)$""")]
	private static partial Regex EntryLine();

	[GeneratedRegex(@"^\s*\[\s*(?<table>[^\[\]]+?)\s*\]\s*(?:#.*)?$")]
	private static partial Regex HeaderLine();

	static int HeaderOf(List<string> lines, string table)
	{
		return lines.FindIndex(line => HeaderLine().Match(line) is { Success: true } match && match.Groups["table"].Value.Trim('"', '\'') == table);
	}

	static int SectionEnd(List<string> lines, int header)
	{
		int next = lines.FindIndex(header + 1, line => HeaderLine().IsMatch(line));

		return next < 0 ? lines.Count : next;
	}

	static int LineOf(List<string> lines, int header, string key)
	{
		return lines.FindIndex(header + 1, SectionEnd(lines, header) - header - 1, line =>
			EntryLine().Match(line) is { Success: true } match && match.Groups["key"].Value.Trim('"', '\'') == key);
	}

	static int EndOf(List<string> lines, int header)
	{
		int end = SectionEnd(lines, header);

		while (end > header + 1 && lines[end - 1].Trim().Length == 0)
		{
			end--;
		}

		return end;
	}

	static Dictionary<string, string> Imports(JsonNode? list)
	{
		return (list as JsonArray ?? [])
			.Select(item => DependencySpec.Parse(item!.GetValue<string>()))
			.ToDictionary(spec => spec.LinkName, spec => spec.WithNames(null, spec.RegistryName).ToString());
	}

	static Dictionary<string, string> Texts(JsonNode? map)
	{
		return (map as JsonObject ?? []).ToDictionary(pair => pair.Key, pair => pair.Value!.GetValue<string>());
	}

	static JsonArray Dependencies(TomlTable root, string source)
	{
		JsonArray imports = [];

		foreach ((string name, string text) in TextEntries(TableIn(root, DependenciesTable, source) ?? [], DependenciesTable, source))
		{
			if (!ImportNameRegex().IsMatch(name))
			{
				throw new CraterException($"{Fmt.File(source)}: {Fmt.Val(name)} in {DependenciesTable} is the name you import, so use letters, digits and _ like {Fmt.Val(name.Replace('-', '_'))}.");
			}

			DependencySpec spec = DependencySpec.Parse(text, $"{DependenciesTable}.{name} in {source}");

			if (spec.Alias is not null)
			{
				throw new CraterException($"{Fmt.File(source)}: write {Fmt.Cmd($"{spec.Alias} = \"{spec.WithNames(null, spec.RegistryName)}\"")} instead of an alias inside {DependenciesTable}.{name}.");
			}

			imports.Add(spec.WithNames(name == spec.Name ? null : name, spec.RegistryName).ToString());
		}

		return imports;
	}

	static JsonArray Overrides(TomlTable root, string source)
	{
		IEnumerable<JsonNode?> specs = TextEntries(TableIn(root, OverridesTable, source) ?? [], OverridesTable, source)
			.Select(entry => (JsonNode?)DependencySpec.Parse(entry.Key + entry.Value, $"{OverridesTable} in {source}").ToString());

		return new JsonArray(specs.ToArray());
	}

	static void AddCrates(TomlTable root, JsonObject manifest, string source)
	{
		if (TableIn(root, WorkspaceTable, source)?.TryGetValue(CratesKey, out object? value) != true || value is false)
		{
			return;
		}

		string folder = value switch
		{
			true => DefaultCratesFolder,
			string text when text.Trim().Length > 0 => text.Trim().Replace('\\', '/').TrimEnd('/'),
			_ => throw Wrong(WorkspaceTable, CratesKey, "true, false or a folder", source),
		};
		JsonArray members = manifest["workspace"] as JsonArray ?? [];

		members.Add($"{folder}/*");
		manifest["workspace"] = members;
	}

	static TomlTable? TableIn(TomlTable root, string name, string source)
	{
		return root.TryGetValue(name, out object? value)
			? value as TomlTable ?? throw new CraterException($"{Fmt.File(source)}: {Fmt.Val(name)} must be a table.")
			: null;
	}

	static IEnumerable<(string Key, string Value)> TextEntries(TomlTable table, string name, string source)
	{
		foreach ((string key, object value) in table)
		{
			yield return (key, value as string ?? throw Wrong(name, key, "text", source));
		}
	}

	static CraterException Wrong(string table, string key, string expected, string source)
	{
		return new CraterException($"{Fmt.File(source)}: {Fmt.Val($"{table}.{key}")} must be {expected}.");
	}

	static JsonNode? ReadText(object value) => value is string text ? JsonValue.Create(text) : null;

	static JsonNode? ReadFlag(object value) => value is bool flag ? JsonValue.Create(flag) : null;

	static JsonNode? ReadList(object value)
	{
		return value is List<object> items && items.All(item => item is string)
			? new JsonArray(items.Select(item => (JsonNode?)JsonValue.Create((string)item)).ToArray())
			: null;
	}

	static JsonNode? ReadTextOrList(object value) => ReadText(value) ?? ReadList(value);
}
