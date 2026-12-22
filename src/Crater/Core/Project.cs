using Crater.Models;
using Crater.Registry;
using Crater.Util;

namespace Crater.Core;

public sealed class Project
{
	public required string Directory { get; init; }
	public required Manifest Manifest { get; init; }
	public required ProjectConfig Config { get; init; }
	public Workspace? Workspace { get; init; }

	public string ManifestPath => Path.Combine(Directory, Manifest.File);
	public string LockPath => Path.Combine(Directory, LockFile.FileName);

	public static Project Load(string startDirectory)
	{
		DirectoryInfo? current = new(startDirectory);

		while (current is not null && Manifest.FindIn(current.FullName).Count == 0)
		{
			current = current.Parent;
		}

		if (current is null)
		{
			throw new CraterException(
				$"{Fmt.File(Manifest.FileName)} not found in {Fmt.File(startDirectory)} or any parent folder. " +
				$"Run {Fmt.Cmd("crater init")} to create a project.");
		}

		return LoadExact(current.FullName);
	}

	public static Project LoadExact(string directory)
	{
		string fullPath = Path.GetFullPath(directory);
		Manifest manifest = Manifest.Load(Manifest.PathIn(fullPath));
		ProjectConfig config = ProjectConfig.Load(fullPath);

		manifest.ValidateCommon();
		config.SkidPackages = manifest.Skid?.PackagesFolder;

		if (!manifest.IsSkid)
		{
			CraterDeclare.Ensure(fullPath, quiet: false);
		}

		return new Project
		{
			Directory = fullPath,
			Manifest = manifest,
			Config = config,
			Workspace = Workspace.Find(fullPath, manifest),
		};
	}

	public string? RegistryLocation
	{
		get
		{
			string[] candidates = [Manifest.RegistryLocation, BuildInfo.DefaultRegistry];

			return candidates.FirstOrDefault(candidate => !string.IsNullOrWhiteSpace(candidate));
		}
	}

	public List<string> RegistryLocations => Manifest.RegistryLocations.Count > 0
		? Manifest.RegistryLocations
		: BuildInfo.DefaultRegistry.Length > 0 ? [BuildInfo.DefaultRegistry] : [];

	public IRegistry? OpenRegistry()
	{
		List<IRegistry> registries = RegistryLocations.Select(location => Registries.Open(location, Directory)).ToList();

		return registries.Count switch
		{
			0 => null,
			1 => registries[0],
			_ => new RegistryChain(registries),
		};
	}

	public IRegistry? OpenPublishRegistry()
	{
		string? location = RegistryLocation;

		return location is null ? null : Registries.Open(location, Directory);
	}

	public IRegistry RequireRegistry()
	{
		IRegistry? registry = OpenRegistry();

		if (registry is null)
		{
			throw new CraterException(
				$"No registry configured. Set {Fmt.Val("registry")} in {Fmt.File(Manifest.File)}, " +
				$"for example {Fmt.Cmd(Manifest.IsSkid ? "registry = \"crater\"" : "\"registry\": \"https://github.com/Owner/crater-registry\"")}.");
		}

		return registry;
	}

	public string Abs(string relative)
	{
		string full = Path.GetFullPath(Path.Combine(Directory, relative));
		string root = Path.GetFullPath(Directory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;

		if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
		{
			throw new CraterException($"Path {Fmt.File(relative)} points outside the project.");
		}

		return full;
	}

	public string Relative(string absolute)
	{
		return Path.GetRelativePath(Directory, absolute).Replace('\\', '/');
	}
}
