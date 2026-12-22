using System.Text.Json;
using System.Text.Json.Serialization;
using Crater.Util;
using Crater.Versioning;

namespace Crater.Models;

public sealed partial class Manifest : IJsonOnDeserialized
{
	public const string FileName = "crater.json";

	[JsonIgnore] public string File { get; private set; } = FileName;

	[JsonPropertyName("name")] public string Name { get; set; } = "";
	[JsonPropertyName("authors")] public List<string> Authors { get; set; } = [];
	[JsonPropertyName("description")] public string Description { get; set; } = "";
	[JsonPropertyName("license")] public string License { get; set; } = "";
	[JsonPropertyName("version")] public string Version { get; set; } = "0.1.0";
	[JsonPropertyName("keywords")] public List<string>? Keywords { get; set; }

	[JsonPropertyName("registry")]
	[JsonConverter(typeof(StringOrListConverter))]
	public List<string> Registry { get; set; } = [];
	[JsonPropertyName("repository")] public string Repository { get; set; } = "";
	[JsonPropertyName("repository_registry")] public string? LegacyRegistry { get; set; }

	[JsonIgnore]
	public List<string> RegistryLocations => (Registry.Count > 0 ? Registry : LegacyRegistry is { Length: > 0 } legacy ? [legacy] : [])
		.Select(entry => Crater.Registry.NamedRegistries.IsKnownName(entry, this) ? Crater.Registry.NamedRegistries.Location(entry, this) : entry)
		.ToList();

	[JsonIgnore] public string RegistryLocation => RegistryLocations.FirstOrDefault() ?? "";

	[JsonPropertyName("publish_also_in")]
	[JsonConverter(typeof(StringOrListConverter))]
	public List<string> PublishAlsoIn { get; set; } = [];

	[JsonIgnore]
	public List<string> PublishAlsoInLocations => PublishAlsoIn
		.Select(entry => Crater.Registry.NamedRegistries.IsKnownName(entry, this) ? Crater.Registry.NamedRegistries.Location(entry, this) : entry)
		.ToList();

	[JsonPropertyName("can_publish")] public bool CanPublish { get; set; }
	[JsonPropertyName("registries")] public Dictionary<string, string>? Registries { get; set; }
	[JsonPropertyName("import_to")] public string ImportTo { get; set; } = "shared";

	[JsonPropertyName("path_to_main")] public string PathToMain { get; set; } = "";
	[JsonPropertyName("icon")] public string? Icon { get; set; }
	[JsonPropertyName("path_to_definition_files")]
	[JsonConverter(typeof(DefinitionFilesConverter))]
	public List<DefinitionFile> DefinitionFiles { get; set; } = [];

	[JsonPropertyName("definition_files")]
	public List<DefinitionFile>? DefinitionOptions
	{
		get => DefinitionFiles.Any(file => file.HasOptions) ? DefinitionFiles.Where(file => file.HasOptions).ToList() : null;
		set => pendingOptions = value;
	}

	List<DefinitionFile>? pendingOptions;

	[JsonPropertyName("path_to_definition_file")] public string? LegacyDefinitionFile { get; set; }
	[JsonPropertyName("definition_priority")] public int? DefinitionPriority { get; set; }
	[JsonPropertyName("definition_show_as_module")] public bool? DefinitionShowAsModule { get; set; }

	[JsonIgnore]
	public List<string> DefinitionPatterns
	{
		get
		{
			IEnumerable<string> legacy = string.IsNullOrWhiteSpace(LegacyDefinitionFile) ? [] : [LegacyDefinitionFile];

			return DefinitionFiles
				.Select(file => file.Path)
				.Concat(legacy)
				.Where(entry => !string.IsNullOrWhiteSpace(entry))
				.Select(entry => entry.Trim())
				.Distinct(StringComparer.OrdinalIgnoreCase)
				.ToList();
		}
	}

	public DefinitionFile? DefinitionOptionsFor(string contentDirectory, string file)
	{
		return DefinitionFiles.FirstOrDefault(entry => entry.HasOptions && Crater.Core.DefinitionLookup.Match(contentDirectory, [file], entry.Path).Contains(file, StringComparer.OrdinalIgnoreCase));
	}

	void MergeDefinitionOptions()
	{
		foreach (DefinitionFile options in pendingOptions ?? [])
		{
			DefinitionFile? entry = DefinitionFiles.FirstOrDefault(file => file.Path == options.Path);

			if (entry is null)
			{
				DefinitionFiles.Add(options);
			}
			else
			{
				entry.Take(options);
			}
		}

		pendingOptions = null;
	}

	[JsonPropertyName("import_client")] public List<string> ImportClient { get; set; } = [];
	[JsonPropertyName("import_server")] public List<string> ImportServer { get; set; } = [];
	[JsonPropertyName("import_develop")] public List<string> ImportDevelop { get; set; } = [];
	[JsonPropertyName("import_skid")] public List<string>? ImportSkid { get; set; }
	[JsonPropertyName("skid")] public SkidOptions? Skid { get; set; }

	[JsonIgnore] public bool IsSkid => Skid is not null;

	[JsonPropertyName("import_relative")] public List<string> ImportRelative { get; set; } = [];
	[JsonPropertyName("relative")] public string Relative { get; set; } = "";

	[JsonPropertyName("vendor_packages")] public VendorPackages? VendorPackages { get; set; }
	[JsonPropertyName("package_root")] public string? PackageRoot { get; set; }

	public static readonly Realm[] PackedVendorRealms = [Realm.Client, Realm.Server];

	public static string VendorField(Realm realm) => $"vendor_packages.{realm.ManifestField()}";

	public List<string> VendorFor(Realm realm) => VendorPackages?.For(realm) ?? [];

	[JsonIgnore] public bool HasVendored => Realms.Luau.Any(realm => VendorFor(realm).Count > 0);

	[JsonIgnore] public bool PacksVendored => PackedVendorRealms.Any(realm => VendorFor(realm).Count > 0);

	[JsonPropertyName("overrides")] public List<string>? Overrides { get; set; }
	[JsonPropertyName("workspace")] public List<string>? Workspace { get; set; }
	[JsonPropertyName("scripts")] public Dictionary<string, string>? Scripts { get; set; }
	[JsonPropertyName("tools")] public Dictionary<string, string>? Tools { get; set; }
	[JsonPropertyName("block_package_scripts")] public bool? BlockPackageScripts { get; set; }
	[JsonPropertyName("allow_scripts_from")] public List<string>? AllowScriptsFrom { get; set; }
	[JsonPropertyName("exclude")] public List<string>? Exclude { get; set; }
	[JsonPropertyName("allow_files")] public List<string>? AllowFiles { get; set; }
	[JsonPropertyName("package_scripts")] public ScriptRules? PackageScriptRules { get; set; }
	[JsonPropertyName("package_files")] public FileRules? PackageFileRules { get; set; }

	[JsonIgnore] public bool ScriptsBlocked => PackageScriptRules?.Block == true || BlockPackageScripts == true;

	[JsonIgnore] public List<string> ScriptsAllowedFrom => Both(PackageScriptRules?.Allow, AllowScriptsFrom);

	[JsonIgnore] public List<string> ExcludedFiles => Both(PackageFileRules?.Exclude, Exclude);

	[JsonIgnore] public List<string> AllowedFiles => Both(PackageFileRules?.Allow, AllowFiles);

	static List<string> Both(List<string>? current, List<string>? old) => [.. (current ?? []).Concat(old ?? []).Distinct()];
	[JsonPropertyName("monorepository-elements")] public Dictionary<string, string>? MonorepositoryElements { get; set; }
	[JsonPropertyName("interface")] public bool? Interface { get; set; }
	[JsonPropertyName("realized_interfaces")] public List<string>? RealizedInterfaces { get; set; }

	[JsonIgnore] public bool IsMonorepository => MonorepositoryElements is { Count: > 0 };

	[JsonIgnore] public bool IsInterface => Interface == true;

	public static readonly string[] EntryFileNames = ["init.luau", "main.luau"];

	[JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }

	public void OnDeserialized()
	{
		MergeDefinitionOptions();

		if (Extra is null)
		{
			return;
		}

		foreach (string label in Extra.Keys.Where(ManifestFile.IsLabel).ToList())
		{
			Extra.Remove(label);
		}
	}

	public List<string> DepsFor(Realm realm) => realm switch
	{
		Realm.Client => ImportClient,
		Realm.Server => ImportServer,
		Realm.Skid => ImportSkid ?? [],
		_ => ImportDevelop,
	};

	public IEnumerable<string> TransitiveDepsFor(Realm realm) => realm switch
	{
		Realm.Client => ImportClient,
		Realm.Server => ImportServer,
		Realm.Skid => ImportSkid ?? [],
		_ => ImportClient.Concat(ImportServer),
	};

	public IEnumerable<(string Raw, bool Relative)> PlacementDepsFor(Realm realm)
	{
		foreach (string raw in TransitiveDepsFor(realm))
		{
			yield return (raw, false);
		}

		if (realm == Realm.Skid)
		{
			yield break;
		}

		foreach (string raw in ImportRelative)
		{
			yield return (raw, true);
		}
	}

	public IEnumerable<DependencySpec> AllDependencies()
	{
		foreach (Realm realm in Realms.All)
		{
			foreach (string raw in DepsFor(realm))
			{
				yield return DependencySpec.Parse(raw, $"{realm.FieldLabel()} in {File}");
			}
		}

		foreach (string raw in ImportRelative)
		{
			yield return DependencySpec.Parse(raw, $"import_relative in {File}");
		}
	}

	public IEnumerable<(Realm Realm, DependencySpec Spec)> AllVendored()
	{
		foreach (Realm realm in Realms.Luau)
		{
			foreach (string raw in VendorFor(realm))
			{
				yield return (realm, DependencySpec.Parse(raw, $"{VendorField(realm)} in {FileName}"));
			}
		}
	}

	void ValidateDefinitionNames()
	{
		DefinitionFile? bad = DefinitionFiles.FirstOrDefault(file => file.Name is string name && !DefinitionNameRegex().IsMatch(name));

		if (bad is not null)
		{
			throw new CraterException($"path_to_definition_files: name {Fmt.Val(bad.Name!)} of {Fmt.File(bad.Path)} must be an identifier like {Fmt.Val("core_types")}, optionally starting with @.");
		}
	}

	[System.Text.RegularExpressions.GeneratedRegex(@"^@?[A-Za-z_][A-Za-z0-9_]*$")]
	private static partial System.Text.RegularExpressions.Regex DefinitionNameRegex();

		void ValidateVendor()
	{
		foreach (string key in (VendorPackages?.Extra?.Keys ?? Enumerable.Empty<string>()).Where(key => !ManifestFile.IsLabel(key)))
		{
			string hint = key is "shared" or "import_shared"
				? $"crater has no shared realm: client packages go to ReplicatedStorage and both sides see them. Use {VendorField(Realm.Client)}."
				: "expected import_client, import_server or import_develop.";

			throw new CraterException($"vendor_packages.{key}: {hint}");
		}

		HashSet<string> imported = AllDependencies().Select(spec => spec.FullName).ToHashSet(StringComparer.OrdinalIgnoreCase);

		foreach ((Realm realm, DependencySpec spec) in AllVendored())
		{
			if (imported.Contains(spec.FullName))
			{
				throw new CraterException(
					$"{Fmt.Pkg(spec.FullName)} is in {Fmt.Val(VendorField(realm))} and in an import list. " +
					$"A dependency is either vendored (shipped inside this package) or imported (installed by the consumer), not both.");
			}
		}

		if (PackageRoot is string root && root.Trim().Length > 0)
		{
			string normalized = Crater.Core.Links.NormalizeRelative(root);
			bool outside = normalized is "" or "." || normalized.Split('/').Contains("..") || Path.IsPathRooted(root);

			if (outside)
			{
				throw new CraterException($"package_root = {Fmt.Val(root)}: must be a folder inside the project, for example {Fmt.Val("bin/core")}.");
			}
		}
	}

	public List<DependencySpec> ParseOverrides()
	{
		List<DependencySpec> overrides = (Overrides ?? [])
			.Select(raw => DependencySpec.Parse(raw, $"overrides in {File}"))
			.ToList();

		DependencySpec? aliased = overrides.FirstOrDefault(spec => spec.Alias is not null);

		if (aliased is not null)
		{
			throw new CraterException($"Override {Fmt.Val(aliased)} cannot have an alias. Aliases belong in the import lists.");
		}

		return overrides;
	}

	public static bool IsFileName(string name)
	{
		return name.Equals(FileName, StringComparison.OrdinalIgnoreCase) || CraterFile.IsName(name);
	}

	public static List<string> FindIn(string directory)
	{
		string json = Path.Combine(directory, FileName);

		return System.IO.File.Exists(json) ? [json, .. CraterFile.FindIn(directory)] : CraterFile.FindIn(directory);
	}

	public static string PathIn(string directory)
	{
		List<string> found = FindIn(directory);

		return found.Count switch
		{
			0 => Path.Combine(directory, FileName),
			1 => found[0],
			_ => throw new CraterException($"{Fmt.File(directory)} has several project files: {string.Join(", ", found.Select(path => Fmt.File(Path.GetFileName(path))))}. Keep one."),
		};
	}

	public static Manifest Load(string path)
	{
		if (!System.IO.File.Exists(path))
		{
			throw new CraterException($"{Fmt.File(path)} not found. Run {Fmt.Cmd("crater init")} to create it.");
		}

		return Parse(System.IO.File.ReadAllText(path), path);
	}

	public static Manifest Parse(string text, string path)
	{
		string name = Path.GetFileName(path);
		Manifest manifest = CraterFile.IsName(name) ? CraterFile.Parse(text, path) : Json.Parse<Manifest>(text, path);

		manifest.File = name;

		return manifest;
	}

	public void ValidateCommon()
	{
		if (ImportTo is not ("client" or "server" or "shared"))
		{
			throw new CraterException($"import_to = {Fmt.Val(ImportTo)}: expected client, server or shared.");
		}

		Relative = NormalizeRelative(Relative);

		foreach (DependencySpec _ in AllDependencies())
		{
		}

		List<DependencySpec> relative = ImportRelative
			.Select(raw => DependencySpec.Parse(raw, $"import_relative in {File}"))
			.ToList();

		foreach (Realm realm in Realms.All)
		{
			HashSet<string> regular = DepsFor(realm)
				.Select(raw => DependencySpec.Parse(raw, $"{realm.FieldLabel()} in {File}").LinkName)
				.ToHashSet(StringComparer.OrdinalIgnoreCase);

			DependencySpec? duplicate = relative.FirstOrDefault(spec => regular.Contains(spec.LinkName));

			if (duplicate is not null)
			{
				throw new CraterException(
					$"{Fmt.Pkg(duplicate.FullName)} is listed in both {Fmt.Val(realm.ManifestField())} and {Fmt.Val("import_relative")}. " +
					$"Keep it in one list.");
			}
		}

		ParseOverrides();
		Skid?.Validate();
		ValidateVendor();
		ValidateDefinitionNames();

		foreach ((string element, string raw) in MonorepositoryElements ?? [])
		{
			DependencySpec.Parse(raw, $"monorepository-elements.{element} in {FileName}");
		}

		string? badInterface = (RealizedInterfaces ?? []).FirstOrDefault(name => !DependencySpec.IsValidPackageName(name.ToLowerInvariant()));

		if (badInterface is not null)
		{
			throw new CraterException($"realized_interfaces: {Fmt.Val(badInterface)} is not an interface name. Expected author/name.");
		}

		if (IsInterface && RealizedInterfaces is { Count: > 0 })
		{
			throw new CraterException($"An interface cannot implement other interfaces. Remove {Fmt.Val("realized_interfaces")} or set {Fmt.Val("interface")} to false.");
		}
	}

	static string NormalizeRelative(string path)
	{
		string result = path.Trim().Replace('\\', '/');

		if (Path.IsPathRooted(result) || result.StartsWith('/'))
		{
			throw new CraterException($"relative = {Fmt.Val(path)}: expected a path inside the package, not an absolute path.");
		}

		while (result.StartsWith("./"))
		{
			result = result[2..];
		}

		result = result.Trim('/');

		if (result == ".")
		{
			return "";
		}

		string[] segments = result.Split('/', StringSplitOptions.RemoveEmptyEntries);

		foreach (string segment in segments)
		{
			if (segment == "..")
			{
				throw new CraterException($"relative = {Fmt.Val(path)}: must stay inside the package.");
			}
		}

		return string.Join('/', segments);
	}

	public void ValidateForPublish()
	{
		if (!DependencySpec.IsValidPackageName(Name))
		{
			throw new CraterException($"Invalid package name {Fmt.Val(Name)}. Expected scope/name (a-z, 0-9, _, -).");
		}

		if (!SemVer.TryParse(Version, out _))
		{
			throw new CraterException($"Bad {Fmt.Val("version")} in {Fmt.File(File)}: {SemVer.Explain(Version)}.");
		}

		ValidateCommon();

		DependencySpec? custom = AllDependencies().FirstOrDefault(spec => spec.RegistryName is string named && !Crater.Registry.NamedRegistries.IsBuiltin(named));

		if (custom is not null)
		{
			throw new CraterException(
				$"{Fmt.Val(custom)} uses your own registry name {Fmt.Val(custom.RegistryName!)}. People who install this package do not have it (and may have no access to a private registry); " +
				$"published packages can only use {Fmt.Val("crater#")}, {Fmt.Val("wally#")}, {Fmt.Val("pesde#")}, {Fmt.Val("forest#")}, {Fmt.Val("ember#")} or {Fmt.Val("luarocks#")}.");
		}

		DependencySpec? local = AllDependencies().FirstOrDefault(spec => spec.Source is not null);

		if (local is not null)
		{
			throw new CraterException(
				$"{Fmt.Val(local)} uses a path or git source. Published packages can only depend on registry packages.");
		}
	}
}

public sealed class VendorPackages
{
	[JsonPropertyName("import_client")] public List<string>? ImportClient { get; set; }
	[JsonPropertyName("import_server")] public List<string>? ImportServer { get; set; }
	[JsonPropertyName("import_develop")] public List<string>? ImportDevelop { get; set; }

	[JsonPropertyName("client")] public List<string>? LegacyClient { get; set; }
	[JsonPropertyName("server")] public List<string>? LegacyServer { get; set; }

	[JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }

	public List<string> For(Realm realm) => realm switch
	{
		Realm.Client => [.. (ImportClient ?? []).Concat(LegacyClient ?? []).Distinct()],
		Realm.Server => [.. (ImportServer ?? []).Concat(LegacyServer ?? []).Distinct()],
		_ => ImportDevelop ?? [],
	};
}

public sealed class ScriptRules
{
	[JsonPropertyName("block")] public bool? Block { get; set; }
	[JsonPropertyName("allow")] public List<string>? Allow { get; set; }
}

public sealed class FileRules
{
	[JsonPropertyName("exclude")] public List<string>? Exclude { get; set; }
	[JsonPropertyName("allow")] public List<string>? Allow { get; set; }
}
