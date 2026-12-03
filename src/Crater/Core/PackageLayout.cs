using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Crater.Models;
using Crater.Util;
using Crater.Versioning;

namespace Crater.Core;

public sealed record PackageCopy(ResolvedPackage Package, string Folder, string ParentFolder, string? ProjectFolder = null);

public sealed class PackageLayout
{
	public const string MarkerFile = ".crater";
	public const string VendorMarkerFile = ".crater-vendor";
	public const string RelativeCopyMarkerFile = ".crater-copy";
	public const string LegacyVendorFolder = "_vendor";
	public const string IsolatedFolder = "_Isolated";

	public Dictionary<ResolvedPackage, string> Folders { get; } = [];
	public Dictionary<string, ResolvedPackage> Aliases { get; } = new(StringComparer.Ordinal);
	public Dictionary<ResolvedPackage, Dictionary<string, ResolvedPackage>> PrivateLinks { get; } = [];
	public List<PackageCopy> RelativeCopies { get; } = [];

	readonly Dictionary<string, ResolvedPackage> names = new(StringComparer.Ordinal);
	readonly Dictionary<string, ResolvedPackage> folderNames = new(StringComparer.OrdinalIgnoreCase);
	readonly Dictionary<string, ResolvedPackage> aliasNames = new(StringComparer.OrdinalIgnoreCase);
	readonly Dictionary<string, ResolvedPackage> placements = new(StringComparer.OrdinalIgnoreCase);
	readonly string folderName;
	readonly string rootRelative;
	bool hasRelativeEdges;

	PackageLayout(string folderName, string rootRelative)
	{
		this.folderName = folderName;
		this.rootRelative = rootRelative;
	}

	public bool HasIsolated => PrivateLinks.Count > 0;
	public bool HasRelative => RelativeCopies.Count > 0 || hasRelativeEdges;

	static readonly ConditionalWeakTable<ResolvedGraph, ConcurrentDictionary<string, PackageLayout>> Planned = new();

	public static PackageLayout Plan(ResolvedGraph graph, string folderName)
	{
		ConcurrentDictionary<string, PackageLayout> byFolder = Planned.GetValue(graph, _ => new ConcurrentDictionary<string, PackageLayout>());

		if (byFolder.TryGetValue(folderName, out PackageLayout? known))
		{
			return known;
		}

		PackageLayout layout = Build(graph, folderName);

		byFolder[folderName] = layout;

		return layout;
	}

	static PackageLayout Build(ResolvedGraph graph, string folderName)
	{
		PackageLayout layout = new(folderName, graph.RelativePath);
		Dictionary<ResolvedPackage, List<string>> incoming = [];

		foreach (ResolvedDependency edge in graph.All.SelectMany(owner => owner.Dependencies).Where(edge => !edge.Relative))
		{
			if (!incoming.TryGetValue(edge.Package, out List<string>? names))
			{
				names = [];
				incoming[edge.Package] = names;
			}

			names.Add(edge.LinkName);
		}

		HashSet<ResolvedPackage> primary = graph.PrimaryPackages();

		foreach (ResolvedDependency root in graph.Roots.Where(edge => !edge.Relative))
		{
			if (!layout.TryClaim(root.LinkName, root.Package, out ResolvedPackage? taken))
			{
				throw layout.Clash(root.LinkName, root.Package, taken!);
			}
		}

		foreach (ResolvedPackage package in primary.Where(package => !layout.Folders.ContainsKey(package)))
		{
			IEnumerable<string> wanted = incoming.GetValueOrDefault(package, [])
				.Append(package.ShortName)
				.Append($"{package.Scope}_{package.ShortName}");

			string name = wanted.FirstOrDefault(layout.IsFreeFolder) ?? layout.NumberedFolder($"{package.Scope}_{package.ShortName}");

			layout.TryClaim(name, package, out _);
		}

		List<ResolvedPackage> isolated = [];

		foreach (ResolvedPackage owner in primary)
		{
			bool clashes = false;

			foreach (ResolvedDependency edge in owner.Dependencies.Where(edge => !edge.Relative))
			{
				if (!layout.TryClaim(edge.LinkName, edge.Package, out _))
				{
					clashes = true;
				}
			}

			if (clashes)
			{
				isolated.Add(owner);
			}
		}

		foreach (ResolvedPackage owner in isolated)
		{
			layout.Isolate(owner);
		}

		layout.PlanRelativeCopies(primary, graph.Roots);

		return layout;
	}

	void PlanRelativeCopies(HashSet<ResolvedPackage> primary, List<ResolvedDependency> roots)
	{
		foreach ((ResolvedPackage package, string folder) in Folders)
		{
			placements[Normalize(folder)] = package;
		}

		foreach ((string alias, ResolvedPackage package) in Aliases)
		{
			placements[Normalize(alias)] = package;
		}

		foreach ((ResolvedPackage owner, Dictionary<string, ResolvedPackage> links) in PrivateLinks)
		{
			string top = Aliases.First(pair => pair.Value == owner).Key;

			foreach ((string link, ResolvedPackage package) in links)
			{
				placements[Normalize($"{PrivateDirectory(top)}/{link}")] = package;
			}
		}

		foreach (ResolvedPackage package in primary.OrderBy(package => Folders[package], StringComparer.Ordinal))
		{
			string folder = Folders[package];
			EnsureDependencies(package, folder, ParentPath(folder), isCopy: false, new HashSet<ResolvedPackage> { package }, depth: 0);
		}

		PlaceRootRelativeCopies(roots);
	}

	void PlaceRootRelativeCopies(List<ResolvedDependency> roots)
	{
		foreach (ResolvedDependency edge in roots.Where(edge => edge.Relative))
		{
			hasRelativeEdges = true;

			string projectParent = RelativeParentFolder("", "", rootRelative);
			string projectFolder = Combine(projectParent, edge.LinkName);
			string folder = PackagesRelative(projectFolder);
			string parent = PackagesRelative(projectParent);

			EnsureCopy(edge.Package, folder, parent, new HashSet<ResolvedPackage>(), depth: 0, edge.Package);
		}
	}

	/// <summary>Folders of the project's own <c>import_relative</c> copies relative to the project root.</summary>
	public static List<string> ProjectRelativeFolders(Manifest manifest)
	{
		if (manifest.ImportRelative.Count == 0)
		{
			return [];
		}

		string parent = RelativeParentFolder("", "", manifest.Relative);

		return manifest.ImportRelative
			.Select(raw => DependencySpec.Parse(raw, $"import_relative in {Manifest.FileName}"))
			.Select(spec => Combine(parent, spec.LinkName))
			.Distinct(StringComparer.Ordinal)
			.ToList();
	}

	// PackageLayout folder names are relative to the packages folder; root-project relative copies
	// live elsewhere in the project and are written with .. from there.
	string PackagesRelative(string projectFolder)
	{
		string path = Normalize(projectFolder);

		if (path.Length == 0)
		{
			path = ".";
		}

		if (folderName.Length == 0)
		{
			return Normalize(path == "." ? "" : path);
		}

		return Normalize(Path.GetRelativePath(folderName, path));
	}

	void EnsureDependencies(ResolvedPackage package, string folder, string parent, bool isCopy, HashSet<ResolvedPackage> ancestors, int depth)
	{
		if (isCopy)
		{
			foreach (ResolvedDependency edge in package.Dependencies.Where(edge => !edge.Relative))
			{
				EnsureCopy(edge.Package, Combine(parent, edge.LinkName), parent, ancestors, depth, package);
			}
		}

		foreach (ResolvedDependency edge in package.Dependencies.Where(edge => edge.Relative))
		{
			hasRelativeEdges = true;

			string relativeParent = RelativeParentFolder(folder, parent, package.Manifest.Relative);
			EnsureCopy(edge.Package, Combine(relativeParent, edge.LinkName), relativeParent, ancestors, depth, package);
		}
	}

	void EnsureCopy(ResolvedPackage package, string folder, string parent, HashSet<ResolvedPackage> ancestors, int depth, ResolvedPackage owner)
	{
		string key = Normalize(folder);

		if (placements.TryGetValue(key, out ResolvedPackage? existing))
		{
			if (existing.Id == package.Id && SameDependencies(existing, package))
			{
				return;
			}

			throw new CraterException(
				$"{Fmt.Pkg(owner.Id)} needs {Fmt.Pkg(package.Id)} at {Fmt.File(key)}, " +
				$"but {Fmt.Pkg(existing.Id)} is already there. Rename one of the dependencies with an alias.");
		}

		if (depth > 32)
		{
			throw new CraterException($"Relative dependencies of {Fmt.Pkg(owner.Id)} are nested too deeply (more than 32 levels).");
		}

		if (!ancestors.Add(package))
		{
			Out.Warn($"{Fmt.Pkg(owner.Id)} has a relative dependency cycle through {Fmt.Pkg(package.Id)}, stopped nesting at {Fmt.File(key)}");
			return;
		}

		placements[key] = package;
		RelativeCopies.Add(new PackageCopy(package, key, parent, ProjectFolderOf(key)));

		EnsureDependencies(package, key, parent, isCopy: true, new HashSet<ResolvedPackage>(ancestors), depth + 1);
	}

	// Copies inside the packages folder are managed with it. Copies outside it belong to the
	// project root and must be named in .gitignore and .craterignore.
	string? ProjectFolderOf(string folder)
	{
		if (!IsOutsidePackages(folder))
		{
			return null;
		}

		List<string> parts = [];

		foreach (string part in $"{folderName}/{folder}".Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries))
		{
			if (part == ".")
			{
				continue;
			}

			if (part == "..")
			{
				if (parts.Count == 0 || parts[^1] == "..")
				{
					return null;
				}

				parts.RemoveAt(parts.Count - 1);
				continue;
			}

			parts.Add(part);
		}

		return parts.Count == 0 ? null : string.Join('/', parts);
	}

	static bool IsOutsidePackages(string folder)
	{
		return folder == ".." || folder.StartsWith("../", StringComparison.Ordinal) || folder.StartsWith("..\\", StringComparison.Ordinal);
	}

	static bool SameDependencies(ResolvedPackage left, ResolvedPackage right)
	{
		static IEnumerable<string> Entries(ResolvedPackage package) => package.Dependencies
			.Select(edge => $"{(edge.Relative ? "relative" : "regular")}:{edge.LockEntry}")
			.OrderBy(entry => entry, StringComparer.Ordinal);

		return Entries(left).SequenceEqual(Entries(right), StringComparer.Ordinal);
	}

	static string RelativeParentFolder(string folder, string parent, string relative)
	{
		string path = Normalize(relative);

		if (path.Length == 0)
		{
			return parent;
		}

		int slash = path.LastIndexOf('/');
		string relativeParent = slash < 0 ? "" : path[..slash];

		return Combine(folder, relativeParent);
	}

	static string ParentPath(string path)
	{
		int slash = path.LastIndexOf('/');

		return slash < 0 ? "" : path[..slash];
	}

	static string Combine(string left, string right)
	{
		if (left.Length == 0)
		{
			return right;
		}

		return right.Length == 0 ? left : left + "/" + right;
	}

	static string Normalize(string path)
	{
		return path.Trim().Replace('\\', '/').Trim('/');
	}

	public static bool IsManaged(string folder)
	{
		return File.Exists(Path.Combine(folder, MarkerFile)) || Directory.Exists(Path.Combine(folder, Layout.LegacyIndexFolder));
	}

	public static Dictionary<string, string> ReadMarker(string folder)
	{
		string path = Path.Combine(folder, MarkerFile);

		return File.Exists(path) ? Json.ReadFile<Dictionary<string, string>>(path) : [];
	}

	public void WriteMarker(string folder, string patchFingerprint, string linkStyle)
	{
		Dictionary<string, string> entries = Folders.ToDictionary(pair => pair.Key.Id, pair => pair.Value);

		entries[FolderBuilder.StyleKey] = linkStyle;

		if (patchFingerprint.Length > 0)
		{
			entries[Patches.MarkerKey] = patchFingerprint;
		}

		for (int index = 0; index < RelativeCopies.Count; index++)
		{
			entries[$"#copy:{index}"] = RelativeCopies[index].Folder;
		}

		Json.WriteText(Path.Combine(folder, MarkerFile), Json.Serialize(entries));
	}

	public static string PrivateDirectory(string top) => $"{IsolatedFolder}/{top}";

	bool TryClaim(string name, ResolvedPackage package, out ResolvedPackage? taken)
	{
		if (names.TryGetValue(name, out taken))
		{
			return taken == package;
		}

		bool isAlias = Folders.ContainsKey(package);
		Dictionary<string, ResolvedPackage> files = isAlias ? aliasNames : folderNames;

		if (files.TryGetValue(name, out taken))
		{
			return false;
		}

		names[name] = package;
		files[name] = package;

		if (isAlias)
		{
			Aliases[name] = package;
		}
		else
		{
			Folders[package] = name;
		}

		return true;
	}

	bool IsFreeFolder(string name) => !names.ContainsKey(name) && !folderNames.ContainsKey(name);

	string NumberedFolder(string name)
	{
		for (int index = 2; ; index++)
		{
			string candidate = $"{name}_{index}";

			if (IsFreeFolder(candidate))
			{
				return candidate;
			}
		}
	}

	void Isolate(ResolvedPackage owner)
	{
		string top = Folders[owner];

		folderNames.Remove(top);
		aliasNames[top] = owner;
		Aliases[top] = owner;
		Folders[owner] = $"{PrivateDirectory(top)}/{top}";

		PrivateLinks[owner] = owner.Dependencies
			.Where(edge => !edge.Relative)
			.ToDictionary(edge => edge.LinkName, edge => edge.Package, StringComparer.Ordinal);
	}

	CraterException Clash(string name, ResolvedPackage wanted, ResolvedPackage taken)
	{
		return new CraterException(
			$"Your project lists two packages under the name {Fmt.Val(name)} in {Fmt.File(folderName)}: {Fmt.Pkg(taken.Id)} and {Fmt.Pkg(wanted.Id)}. " +
			$"Give one of them another name, for example {Fmt.Cmd($"\"{name}2:{wanted.Name}^\"")}.");
	}
}
