using Crater.Models;
using Crater.Registry;
using Crater.Versioning;

namespace Crater.Core;

public sealed class ResolvedPackage
{
	public required string Name { get; init; }
	public required RegistryRelease Release { get; init; }
	public required IRegistry Registry { get; init; }
	public List<ResolvedDependency> Dependencies { get; } = [];

	public SemVer Version => Release.SemVer;
	public Manifest Manifest => Release.Manifest;
	public string Scope => Name[..Name.IndexOf('/')];
	public string ShortName => Name[(Name.IndexOf('/') + 1)..];
	public string Id => $"{Name}@{Version}";
	public bool IsSource => Registry is SourceRegistry;

	public override string ToString() => Id;
}

public sealed record ResolvedDependency(string LinkName, ResolvedPackage Package, bool Relative = false)
{
	public bool IsAliased => LinkName != Package.ShortName;

	public string LockEntry => IsAliased ? $"{LinkName}:{Package.Id}" : Package.Id;

	public static (string? Alias, string Id) ParseLockEntry(string entry)
	{
		int colon = entry.IndexOf(':');

		if (colon < 0)
		{
			return (null, entry);
		}

		return (entry[..colon], entry[(colon + 1)..]);
	}
}

public sealed class ResolvedGraph
{
	public required Realm Realm { get; init; }
	public List<ResolvedDependency> Roots { get; init; } = [];
	public List<ResolvedPackage> All { get; init; } = [];
	public List<string> Notes { get; init; } = [];
	public string? VendorFolder { get; init; }

	/// <summary>The project's own <c>relative</c> folder, used to place its <c>import_relative</c> copies.</summary>
	public string RelativePath { get; init; } = "";

	public bool IsVendor => VendorFolder is not null;

	public static ResolvedGraph Empty(Realm realm) => new() { Realm = realm };

	public ResolvedGraph AsVendor(string folder) => new()
	{
		Realm = Realm,
		Roots = Roots,
		All = All,
		Notes = Notes,
		VendorFolder = folder,
		RelativePath = RelativePath,
	};

	public HashSet<ResolvedPackage> PrimaryPackages()
	{
		HashSet<ResolvedPackage> primary = [];
		Queue<ResolvedPackage> queue = new(Roots.Where(edge => !edge.Relative).Select(edge => edge.Package));

		while (queue.TryDequeue(out ResolvedPackage? package))
		{
			if (!primary.Add(package))
			{
				continue;
			}

			foreach (ResolvedDependency edge in package.Dependencies.Where(edge => !edge.Relative))
			{
				queue.Enqueue(edge.Package);
			}
		}

		return primary;
	}
}
