using System.Security.Cryptography;
using System.Text;
using Crater.Models;
using Crater.Registry;
using Crater.Util;
using Crater.Versioning;

namespace Crater.Core;

public sealed class SkidFolder(Project project, Prompter prompt)
{
	public const string MapFile = "packages.toml";

	const int MapVersion = 1;
	const string ContentKey = "#sha:";
	const string LocalKey = "#local";

	string FolderName => project.Config.FolderFor(Realm.Skid);

	string Folder => project.Abs(FolderName);

	public static bool IsLocal(LockedPackage package) => package.Source is not null && package.Commit is null;

	public List<ResolvedPackage> PackagesToCopy(ResolvedGraph graph)
	{
		if (graph.All.Count == 0)
		{
			return [];
		}

		Dictionary<string, string> marker = PackageLayout.ReadMarker(Folder);

		return graph.All
			.Where(package => !IsLocal(package))
			.Where(package => marker.GetValueOrDefault(ContentKey + package.Id) != package.Release.Sha256 || !Directory.Exists(Path.Combine(Folder, package.Name)))
			.ToList();
	}

	public bool IsCurrent(IReadOnlyCollection<LockedPackage> packages)
	{
		if (packages.Count == 0)
		{
			return !Directory.Exists(Folder) || !PackageLayout.IsManaged(Folder);
		}

		string map = Path.Combine(Folder, MapFile);

		if (!File.Exists(map) || File.ReadAllText(map) != MapText(packages))
		{
			return false;
		}

		return packages.All(package => Directory.Exists(DirectoryOf(package))) && Same(PackageLayout.ReadMarker(Folder), Marker(packages));
	}

	public void Build(ResolvedGraph graph, IReadOnlyCollection<LockedPackage> packages, IReadOnlyDictionary<ResolvedPackage, string> prepared)
	{
		if (IsCurrent(packages))
		{
			return;
		}

		if (packages.Count == 0)
		{
			Remove();
			return;
		}

		RequireOwnFolder();

		string list = string.Join(", ", packages.Select(package => Fmt.Pkg(package.Id)));

		if (!prompt.Confirm($"{(Directory.Exists(Folder) ? "Update" : "Create")} folder {Fmt.File(FolderName)} ({Fmt.Plural(packages.Count, "package", "packages")}: {list})"))
		{
			throw new CraterException("Installation cancelled.");
		}

		Directory.CreateDirectory(Folder);
		RemoveOthers(packages);

		foreach (ResolvedPackage package in graph.All.Where(prepared.ContainsKey))
		{
			string destination = Path.Combine(Folder, package.Name);

			if (Directory.Exists(destination))
			{
				Directory.Delete(destination, recursive: true);
			}

			Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
			Directory.Move(prepared[package], destination);
		}

		Json.WriteText(Path.Combine(Folder, MapFile), MapText(packages));
		Json.WriteText(Path.Combine(Folder, PackageLayout.MarkerFile), Json.Serialize(Marker(packages)));
	}

	static bool IsLocal(ResolvedPackage package) => package.Registry is SourceRegistry { Commit: null };

	static bool Same(Dictionary<string, string> left, Dictionary<string, string> right)
	{
		return left.Count == right.Count && left.All(pair => right.GetValueOrDefault(pair.Key) == pair.Value);
	}

	string DirectoryOf(LockedPackage package)
	{
		return IsLocal(package)
			? Path.GetFullPath(Path.Combine(project.Directory, DependencySource.Parse(package.Source!, "").Location))
			: Path.Combine(Folder, package.Name);
	}

	string MapText(IEnumerable<LockedPackage> packages)
	{
		StringBuilder text = new($"version = {MapVersion}\n");

		foreach (LockedPackage package in packages.OrderBy(package => package.Name, StringComparer.Ordinal))
		{
			text.Append($"\n[packages.{TomlText.Quote(package.Name)}]\n");
			text.Append($"version = {TomlText.Quote(package.Version)}\n");
			text.Append($"path = {TomlText.Quote(project.Relative(DirectoryOf(package)))}\n");
		}

		return text.ToString();
	}

	Dictionary<string, string> Marker(IReadOnlyCollection<LockedPackage> packages)
	{
		Dictionary<string, string> entries = [];

		foreach (LockedPackage package in packages)
		{
			entries[package.Id] = Path.GetRelativePath(Folder, DirectoryOf(package)).Replace('\\', '/');

			if (!IsLocal(package))
			{
				entries[ContentKey + package.Id] = package.Sha256;
			}
		}

		entries[LocalKey] = LocalFingerprint(packages);

		return entries;
	}

	string LocalFingerprint(IEnumerable<LockedPackage> packages)
	{
		StringBuilder text = new();

		foreach (string directory in packages.Where(IsLocal).Select(DirectoryOf).Order(StringComparer.Ordinal))
		{
			text.Append(project.Relative(directory)).Append('\n');
			text.Append(string.Concat(Manifest.FindIn(directory).Select(File.ReadAllText))).Append('\n');
		}

		foreach (string member in project.Workspace?.Members.Keys.Order(StringComparer.Ordinal) ?? Enumerable.Empty<string>())
		{
			text.Append(member).Append('\n');
		}

		return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
	}

	void RequireOwnFolder()
	{
		bool foreign = Directory.Exists(Folder) && !PackageLayout.IsManaged(Folder) && Directory.EnumerateFileSystemEntries(Folder).Any();

		if (foreign)
		{
			throw new CraterException(
				$"Folder {Fmt.File(FolderName)} exists, is not empty and was not created by crater. " +
				$"Rename it or set a different {Fmt.Val("packages")} in {Fmt.Val("[build]")} of {Fmt.File(project.Manifest.File)}.");
		}
	}

	void RemoveOthers(IEnumerable<LockedPackage> packages)
	{
		HashSet<string> kept = packages.Where(package => !IsLocal(package)).Select(package => package.Name).ToHashSet(StringComparer.Ordinal);

		foreach (string scope in Directory.EnumerateDirectories(Folder))
		{
			foreach (string package in Directory.EnumerateDirectories(scope))
			{
				if (!kept.Contains($"{Path.GetFileName(scope)}/{Path.GetFileName(package)}"))
				{
					Directory.Delete(package, recursive: true);
				}
			}

			if (!Directory.EnumerateFileSystemEntries(scope).Any())
			{
				Directory.Delete(scope);
			}
		}
	}

	void Remove()
	{
		if (prompt.Confirm($"Delete folder {Fmt.File(FolderName)} ({CraterFile.DependenciesTable} is now empty)"))
		{
			Directory.Delete(Folder, recursive: true);
		}
	}
}
