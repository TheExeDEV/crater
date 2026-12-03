using System.Text.Json.Nodes;
using Crater.Models;
using Crater.Util;

namespace Crater.Core;

public sealed class FolderBuilder(Project project, Prompter prompt)
{
	static readonly string[] InitFiles = ["init.luau", "init.lua"];

	public bool IsUpToDate(ResolvedGraph graph, LockFile oldLock)
	{
		HashSet<ResolvedPackage> primary = graph.PrimaryPackages();
		List<LockedPackage> current = graph.All
			.Select(package => LockedPackage.From(graph.Realm, graph, package, project.Directory, primary.Contains(package)))
			.ToList();

		List<LockedPackage> previous = oldLock.ForGraph(graph).ToList();

		if (Json.Serialize(current) != Json.Serialize(previous))
		{
			return false;
		}

		string? folderName = FolderOf(graph);

		if (folderName is null)
		{
			return graph.All.Count == 0;
		}

		string folder = project.Abs(folderName);

		if (graph.All.Count == 0)
		{
			return !PackageLayout.IsManaged(folder);
		}

		if (!File.Exists(Path.Combine(folder, PackageLayout.MarkerFile)))
		{
			return false;
		}

		if (graph.IsVendor && !File.Exists(Path.Combine(folder, PackageLayout.VendorMarkerFile)))
		{
			return false;
		}

		string patches = Patches.Fingerprint(project, graph.All);

		if (PackageLayout.ReadMarker(folder).GetValueOrDefault(Patches.MarkerKey, "") != patches)
		{
			return false;
		}

		PackageLayout layout = PackageLayout.Plan(graph, folderName);
		Dictionary<string, string> installed = PackageLayout.ReadMarker(folder)
			.Where(pair => !pair.Key.StartsWith('#'))
			.ToDictionary(pair => pair.Key, pair => pair.Value);

		bool sameVersions = installed.Count == primary.Count &&
			primary.All(package => installed.GetValueOrDefault(package.Id) == layout.Folders[package]);

		if (!sameVersions)
		{
			return false;
		}

		bool packagesPresent = layout.Folders.Values.All(name => Directory.Exists(Path.Combine(folder, name)));
		bool aliasesPresent = layout.Aliases.Keys.All(name => File.Exists(Path.Combine(folder, name + ".luau")));
		bool copiesPresent = layout.RelativeCopies.All(copy => Directory.Exists(Path.Combine(folder, copy.Folder)));

		return packagesPresent && aliasesPresent && copiesPresent;
	}

	public const string StyleKey = "#style";

	public HashSet<ResolvedPackage> PackagesToExtract(ResolvedGraph graph)
	{
		string? folderName = FolderOf(graph);

		if (folderName is null || graph.All.Count == 0)
		{
			return [.. graph.All];
		}

		string folder = project.Abs(folderName);
		PackageLayout layout = PackageLayout.Plan(graph, folderName);

		if (layout.HasRelative)
		{
			return [.. graph.All];
		}

		Dictionary<string, string> previous = PackageLayout.ReadMarker(folder);
		bool hadIsolated = previous.Values.Any(value => value.StartsWith(PackageLayout.IsolatedFolder + "/", StringComparison.Ordinal));
		bool reusable = File.Exists(Path.Combine(folder, PackageLayout.MarkerFile)) &&
			!layout.HasIsolated && !hadIsolated &&
			!Directory.Exists(Path.Combine(folder, Layout.LegacyIndexFolder)) &&
			previous.GetValueOrDefault(StyleKey) == project.Config.LinkStyle &&
			previous.GetValueOrDefault(Patches.MarkerKey, "") == Patches.Fingerprint(project, graph.All);

		if (!reusable)
		{
			return [.. graph.All];
		}

		return graph.All
			.Where(package => previous.GetValueOrDefault(package.Id) != layout.Folders[package] || !Directory.Exists(Path.Combine(folder, layout.Folders[package])))
			.ToHashSet();
	}

	public void Build(ResolvedGraph graph, IReadOnlyDictionary<ResolvedPackage, string> prepared)
	{
		if (graph.All.Count == 0)
		{
			RemoveEmpty(graph);
			return;
		}

		string folderName = graph.VendorFolder ?? project.Config.FolderFor(graph.Realm);
		string folder = project.Abs(folderName);
		PackageLayout layout = PackageLayout.Plan(graph, folderName);

		EnsureManaged(FolderField(graph), folderName, folder);

		if (layout.HasRelative)
		{
			BuildWithRelative(graph, prepared, folderName, folder, layout);
			return;
		}

		HashSet<ResolvedPackage> changed = PackagesToExtract(graph);
		bool full = changed.Count == graph.All.Count;
		HashSet<string> keptFolders = graph.All.Where(package => !changed.Contains(package)).Select(package => layout.Folders[package]).ToHashSet(OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase);
		int removed = PackageLayout.ReadMarker(folder).Keys.Count(key => !key.StartsWith('#') && graph.All.All(package => package.Id != key));

		string action = !Directory.Exists(folder) ? "Create" : full ? "Rebuild" : "Update";
		string list = string.Join(", ", changed.Select(package => Fmt.Pkg(package.Id)));
		string summary = full
			? $"{Fmt.Plural(graph.All.Count, "package", "packages")}: {list}"
			: $"{(changed.Count > 0 ? $"add {list}, " : "")}{(removed > 0 ? $"remove {removed}, " : "")}keep {keptFolders.Count}";

		if (!prompt.Confirm($"{action} folder {Fmt.File(folderName)} ({summary})"))
		{
			throw new CraterException("Installation cancelled.");
		}

		if (full && Directory.Exists(folder))
		{
			Directory.Delete(folder, recursive: true);
		}

		Directory.CreateDirectory(folder);

		foreach (string entry in Directory.EnumerateFileSystemEntries(folder))
		{
			string name = Path.GetFileName(entry);

			if (name == PackageLayout.MarkerFile || keptFolders.Contains(name))
			{
				continue;
			}

			if (Directory.Exists(entry))
			{
				Directory.Delete(entry, recursive: true);
			}
			else
			{
				File.Delete(entry);
			}
		}

		Dictionary<ResolvedPackage, Extracted> extracted = ExtractPackages(graph, prepared, folder, layout, changed);

		WriteAliases(layout, extracted, folder);
		WritePesdeLinks(graph, layout, extracted, folder);
		layout.WriteMarker(folder, Patches.Fingerprint(project, graph.All), project.Config.LinkStyle);

		if (graph.IsVendor)
		{
			WriteVendorMarker(graph, folder);
		}
		Report(graph.All.Where(changed.Contains), extracted, layout, folder);
	}

	void BuildWithRelative(ResolvedGraph graph, IReadOnlyDictionary<ResolvedPackage, string> prepared, string folderName, string folder, PackageLayout layout)
	{
		string action = Directory.Exists(folder) ? "Rebuild" : "Create";
		string list = string.Join(", ", graph.All.Select(package => Fmt.Pkg(package.Id)));
		string summary = $"{Fmt.Plural(graph.All.Count, "package", "packages")}: {list}";

		if (!prompt.Confirm($"{action} folder {Fmt.File(folderName)} ({summary})"))
		{
			throw new CraterException("Installation cancelled.");
		}

		RemoveRootCopies(folder);

		if (Directory.Exists(folder))
		{
			Directory.Delete(folder, recursive: true);
		}

		Directory.CreateDirectory(folder);

		string stageRoot = Path.Combine(folder, ".crater-stage");
		Directory.CreateDirectory(stageRoot);

		Dictionary<ResolvedPackage, Extracted> extracted = [];
		Dictionary<ResolvedPackage, string> staged = [];
		string style = project.Config.LinkStyle;

		try
		{
			int index = 0;

			foreach (ResolvedPackage package in graph.All)
			{
				string stage = Path.Combine(stageRoot, index.ToString());
				index++;

				Directory.CreateDirectory(stage);
				CopyDirectory(prepared[package], stage);

				string stageName = layout.Folders.TryGetValue(package, out string? primaryFolder)
					? Path.GetFileName(primaryFolder)
					: CopyName(layout, package);

				PackageFiles.NameRojoProject(stage, stageName);
				Patches.Apply(project, package, stage);

				PackageEntry entry = PackageEntry.Analyze(stage, package.Manifest.PathToMain, package.Name);
				List<TypeExport> types = entry.MainFile is null ? [] : TypeExports.Parse(File.ReadAllText(entry.MainFile));

				if (Links.NeedsInit(entry) && !PackageEntry.HasRojoProject(stage))
				{
					WriteInit(package, stage, Links.PackageInit(package, style, entry, types));
				}

				extracted[package] = new Extracted(entry, types);
				staged[package] = stage;
			}

			foreach ((ResolvedPackage package, string primaryFolder) in layout.Folders)
			{
				CopyDirectory(staged[package], Path.Combine(folder, primaryFolder));
			}

			WriteAliases(layout, extracted, folder);

			foreach (PackageCopy copy in layout.RelativeCopies)
			{
				string destination = Path.Combine(folder, copy.Folder);

				if (Directory.Exists(destination) || File.Exists(destination) || File.Exists(destination + ".luau"))
				{
					if (!IsManagedCopy(destination))
					{
						throw new CraterException(
							$"{Fmt.Pkg(copy.Package.Id)} needs to be at {Fmt.File(copy.Folder)}, but that path is already used. " +
							$"Rename the dependency with an alias.");
					}

					Directory.Delete(destination, recursive: true);
				}

				CopyDirectory(staged[copy.Package], destination);

				if (copy.ProjectFolder is not null)
				{
					File.WriteAllText(Path.Combine(destination, PackageLayout.RelativeCopyMarkerFile), copy.Package.Id);
				}
			}
		}
		finally
		{
			if (Directory.Exists(stageRoot))
			{
				Directory.Delete(stageRoot, recursive: true);
			}
		}

		layout.WriteMarker(folder, Patches.Fingerprint(project, graph.All), style);
		Report(layout.Folders.Keys, extracted, layout, folder);
	}

	static string CopyName(PackageLayout layout, ResolvedPackage package)
	{
		List<PackageCopy> copies = layout.RelativeCopies.Where(copy => copy.Package == package).ToList();

		return copies.Count == 1 ? Path.GetFileName(copies[0].Folder) : package.ShortName;
	}

	static void CopyDirectory(string source, string destination)
	{
		Directory.CreateDirectory(destination);

		foreach (string file in Directory.EnumerateFiles(source))
		{
			File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), overwrite: true);
		}

		foreach (string directory in Directory.EnumerateDirectories(source))
		{
			CopyDirectory(directory, Path.Combine(destination, Path.GetFileName(directory)));
		}
	}


	sealed record Extracted(PackageEntry Entry, List<TypeExport> Types);

	static void WriteVendorMarker(ResolvedGraph graph, string folder)
	{
		JsonObject marker = new()
		{
			["realm"] = graph.Realm.Key(),
			["packages"] = new JsonArray(graph.All.Select(package => package.Id).Order(StringComparer.Ordinal).Select(id => (JsonNode?)id).ToArray()),
		};

		Json.WriteText(Path.Combine(folder, PackageLayout.VendorMarkerFile), Json.Serialize(marker));
	}

	string? FolderOf(ResolvedGraph graph) => graph.VendorFolder ?? project.Config.TryFolderFor(graph.Realm);

	static string FolderField(ResolvedGraph graph) => graph.IsVendor ? ProjectConfig.VendorFolderField(graph.Realm) : ProjectConfig.FolderField(graph.Realm);

	void RemoveEmpty(ResolvedGraph graph)
	{
		string? folderName = FolderOf(graph);

		if (folderName is null)
		{
			return;
		}

		string folder = project.Abs(folderName);

		if (!PackageLayout.IsManaged(folder))
		{
			return;
		}

		string field = graph.IsVendor ? Manifest.VendorField(graph.Realm) : graph.Realm.ManifestField();

		if (!prompt.Confirm($"Delete folder {Fmt.File(folderName)} ({field} is now empty)"))
		{
			return;
		}

		RemoveRootCopies(folder);
		Directory.Delete(folder, recursive: true);

		string? parent = Path.GetDirectoryName(folder);

		if (graph.IsVendor && parent is not null && Directory.Exists(parent) && !Directory.EnumerateFileSystemEntries(parent).Any())
		{
			Directory.Delete(parent);
		}
	}

	void RemoveRootCopies(string folder)
	{
		foreach ((string key, string value) in PackageLayout.ReadMarker(folder))
		{
			if (!key.StartsWith("#copy:", StringComparison.Ordinal) || !IsOutside(value))
			{
				continue;
			}

			string destination = Path.GetFullPath(Path.Combine(folder, value));
			string root = Path.GetFullPath(project.Directory).TrimEnd(Path.DirectorySeparatorChar);

			if (!destination.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}

			if (Directory.Exists(destination))
			{
				Directory.Delete(destination, recursive: true);
			}
			else if (File.Exists(destination))
			{
				File.Delete(destination);
			}
		}
	}

	static bool IsOutside(string folder)
	{
		return folder == ".." || folder.StartsWith("../", StringComparison.Ordinal) || folder.StartsWith("..\\", StringComparison.Ordinal);
	}

	static bool IsManagedCopy(string destination)
	{
		return Directory.Exists(destination) && File.Exists(Path.Combine(destination, PackageLayout.RelativeCopyMarkerFile));
	}

	static void EnsureManaged(string field, string folderName, string folder)
	{
		if (!Directory.Exists(folder))
		{
			return;
		}

		bool empty = !Directory.EnumerateFileSystemEntries(folder).Any();

		if (PackageLayout.IsManaged(folder) || empty)
		{
			return;
		}

		throw new CraterException(
			$"Folder {Fmt.File(folderName)} exists, is not empty and was not created by crater. " +
			$"Rename it or set a different {field} in {Fmt.File(ProjectConfig.FileName)}.");
	}

	Dictionary<ResolvedPackage, Extracted> ExtractPackages(
		ResolvedGraph graph,
		IReadOnlyDictionary<ResolvedPackage, string> prepared,
		string folder,
		PackageLayout layout,
		HashSet<ResolvedPackage> changed)
	{
		Dictionary<ResolvedPackage, Extracted> extracted = [];
		string style = project.Config.LinkStyle;

		foreach (ResolvedPackage package in graph.All)
		{
			string content = Path.Combine(folder, layout.Folders[package]);

			if (!changed.Contains(package))
			{
				PackageEntry kept = PackageEntry.Analyze(content, package.Manifest.PathToMain, package.Name);

				extracted[package] = new Extracted(kept, kept.MainFile is null ? [] : TypeExports.Parse(File.ReadAllText(kept.MainFile)));
				continue;
			}

			Directory.CreateDirectory(Path.GetDirectoryName(content)!);
			Directory.Move(prepared[package], content);
			PackageFiles.NameRojoProject(content, Path.GetFileName(layout.Folders[package]));
			Patches.Apply(project, package, content);

			PackageEntry entry = PackageEntry.Analyze(content, package.Manifest.PathToMain, package.Name);
			List<TypeExport> types = entry.MainFile is null ? [] : TypeExports.Parse(File.ReadAllText(entry.MainFile));

			if (Links.NeedsInit(entry) && !PackageEntry.HasRojoProject(content))
			{
				WriteInit(package, content, Links.PackageInit(package, style, entry, types));
			}

			extracted[package] = new Extracted(entry, types);
		}

		return extracted;
	}


	static void WriteInit(ResolvedPackage package, string content, string text)
	{
		string? existing = InitFiles.FirstOrDefault(name => File.Exists(Path.Combine(content, name)));

		if (existing is not null)
		{
			Out.Warn($"{Fmt.Pkg(package.Id)} has its own {existing} that is not its main module, require uses that file");
			return;
		}

		File.WriteAllText(Path.Combine(content, "init.luau"), text);
	}

	void WriteAliases(PackageLayout layout, Dictionary<ResolvedPackage, Extracted> extracted, string folder)
	{
		string style = project.Config.LinkStyle;

		foreach ((string alias, ResolvedPackage package) in layout.Aliases)
		{
			Extracted target = extracted[package];
			List<TypeExport> types = target.Entry.Kind == EntryKind.Module ? target.Types : [];

			File.WriteAllText(Path.Combine(folder, alias + ".luau"), Links.Alias(layout.Folders[package], style, types));
		}

		foreach ((ResolvedPackage owner, Dictionary<string, ResolvedPackage> links) in layout.PrivateLinks)
		{
			string top = layout.Aliases.First(pair => pair.Value == owner).Key;
			string directory = Path.Combine(folder, PackageLayout.IsolatedFolder, top);

			Directory.CreateDirectory(directory);

			foreach ((string link, ResolvedPackage package) in links)
			{
				Extracted target = extracted[package];
				List<TypeExport> types = target.Entry.Kind == EntryKind.Module ? target.Types : [];

				File.WriteAllText(Path.Combine(directory, link + ".luau"), Links.PrivateLink(layout.Folders[package], style, types));
			}

			Out.Dim($"  {owner.Id}: its dependencies clash with other packages by name, so it gets its own links in {PackageLayout.IsolatedFolder}/{top}");
		}
	}

	void WritePesdeLinks(ResolvedGraph graph, PackageLayout layout, Dictionary<ResolvedPackage, Extracted> extracted, string folder)
	{
		string style = project.Config.LinkStyle;

		foreach (ResolvedPackage package in graph.All)
		{
			string links = Path.Combine(folder, layout.Folders[package], PackageFiles.PesdeLinkFolder);

			if (!Directory.Exists(links))
			{
				continue;
			}

			foreach (ResolvedDependency dependency in package.Dependencies)
			{
				string file = Path.Combine(links, dependency.LinkName + ".luau");
				Extracted target = extracted[dependency.Package];
				List<TypeExport> types = target.Entry.Kind == EntryKind.Module ? target.Types : [];

				if (File.Exists(file))
				{
					File.WriteAllText(file, Links.PrivateLink(dependency.LinkName, style, types));
				}
			}
		}
	}

	static void Report(IEnumerable<ResolvedPackage> packages, Dictionary<ResolvedPackage, Extracted> extracted, PackageLayout layout, string folder)
	{
		foreach (ResolvedPackage package in packages)
		{
			Extracted item = extracted[package];

			if (item.Entry.Kind == EntryKind.Missing)
			{
				string name = layout.Folders[package];
				string? example = ExampleModule(Path.Combine(folder, name));
				string hint = example is null
					? "it has no Luau modules"
					: $"require its modules by path, for example {Fmt.Cmd($"require(Packages[\"{name}\"]{example})")}";

				Out.Info($"  {Fmt.Pkg(package.Id)} has no main module: {hint}");
			}

			foreach (TypeExport type in item.Types.Where(type => type.Approximated))
			{
				Out.Dim($"  {package.Id}: default of type {type.Name} uses names not visible outside the module, re-exported as any");
			}
		}
	}

	static string? ExampleModule(string content)
	{
		string? file = Directory.EnumerateFiles(content, "*", SearchOption.AllDirectories)
			.Where(path => Path.GetExtension(path) is ".luau" or ".lua")
			.Where(path => !Path.GetFileNameWithoutExtension(path).Contains('.'))
			.Select(path => Path.GetRelativePath(content, path).Replace('\\', '/'))
			.OrderBy(path => path.Count(character => character == '/'))
			.ThenBy(path => path, StringComparer.Ordinal)
			.FirstOrDefault(path => path.Contains('/'));

		if (file is null)
		{
			return null;
		}

		List<string> segments = Links.MainSegments(file);

		return string.Concat(segments.Select(segment => $"[\"{segment}\"]"));
	}
}

