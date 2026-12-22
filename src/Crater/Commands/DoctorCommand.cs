using System.Text.Json.Nodes;
using Crater.Core;
using Crater.Integrations;
using Crater.Models;
using Crater.Registry;
using Crater.Util;
using Crater.Versioning;

namespace Crater.Commands;

public static class DoctorCommand
{
	sealed class Report
	{
		public int Errors { get; private set; }
		public int Warnings { get; private set; }

		public void Pass(string message) => Out.Ok(message);

		public void Warn(string message)
		{
			Warnings++;
			Out.Warn(message);
		}

		public void Fail(string message)
		{
			Errors++;
			Out.Error(message);
		}
	}

	public static async Task<int> RunAsync()
	{
		Report report = new();
		Project project;

		try
		{
			project = Common.LoadProject();
			report.Pass($"{Fmt.File(project.Manifest.File)} and {Fmt.File(ProjectConfig.FileName)} are valid");
		}
		catch (CraterException exception)
		{
			report.Fail(exception.Message);
			return 1;
		}

		List<DependencySpec> specs = project.Manifest.AllDependencies().ToList();
		LockFile lockFile = LockFile.Load(project.LockPath);

		await RunAsync("registry", () => CheckRegistryAsync(project, specs, report), report);
		await RunAsync("git", () => Task.Run(() => CheckGit(specs, report)), report);
		await RunAsync("local dependencies", () => Task.Run(() => CheckLocalSources(project, specs, report)), report);
		await RunAsync("crater.lock", () => Task.Run(() => CheckLock(project, lockFile, report)), report);
		await RunAsync("package folders", () => Task.Run(() => CheckFolders(project, lockFile, report)), report);
		await RunAsync("leftovers", () => Task.Run(() => CheckLeftovers(project, report)), report);

		if (project.Manifest.IsSkid)
		{
			await RunAsync("SkidLang", () => Task.Run(() => CheckSkid(project, report)), report);
		}
		else
		{
			await RunAsync(".luaurc", () => Task.Run(() => CheckLuauRc(project, lockFile, report)), report);
			await RunAsync("VS Code settings", () => Task.Run(() => CheckVsCode(project, report)), report);
			await RunAsync("Rojo project", () => Task.Run(() => CheckRojo(project, lockFile, report)), report);
		}

		await RunAsync("workspace", () => Task.Run(() => CheckWorkspace(project, report)), report);

		Out.Info("");

		if (report.Errors > 0)
		{
			Out.Error($"{Fmt.Plural(report.Errors, "problem", "problems")}, {Fmt.Plural(report.Warnings, "warning", "warnings")}");
			return 1;
		}

		Out.Ok(report.Warnings == 0 ? "No problems found" : $"No problems, {Fmt.Plural(report.Warnings, "warning", "warnings")}");

		return 0;
	}

	static async Task RunAsync(string name, Func<Task> check, Report report)
	{
		try
		{
			await check();
		}
		catch (CraterException exception)
		{
			report.Fail(exception.Message);
		}
		catch (Exception exception) when (Environment.GetEnvironmentVariable("CRATER_DEBUG") is null)
		{
			report.Fail($"The {name} check failed: {Program.Describe(exception)} (set {Fmt.Cmd("CRATER_DEBUG=1")} for details)");
		}
	}

	static async Task CheckRegistryAsync(Project project, List<DependencySpec> specs, Report report)
	{
		DependencySpec? sample = specs.FirstOrDefault(spec => spec.Source is null && project.Workspace?.MemberDirectory(spec.FullName) is null);

		if (sample is null)
		{
			return;
		}

		IRegistry? registry = project.OpenRegistry();

		if (registry is null)
		{
			report.Fail($"Dependencies need a registry, but none is configured. Set {Fmt.Val("registry")} in {Fmt.File(project.Manifest.File)}.");
			return;
		}

		try
		{
			RegistryIndex? index = await registry.GetIndexAsync(sample.FullName);

			if (index is null)
			{
				report.Warn($"Registry {Fmt.File(registry.Location)} is reachable, but {Fmt.Pkg(sample.FullName)} is not in it");
				return;
			}

			report.Pass($"Registry {Fmt.File(registry.Location)} is reachable");
		}
		catch (CraterException exception)
		{
			report.Fail($"Registry {Fmt.File(registry.Location)} is not reachable: {exception.Message}");
		}
	}

	static void CheckGit(List<DependencySpec> specs, Report report)
	{
		bool needsGit = specs.Any(spec => spec.Source?.Kind == SourceKind.Git);

		if (!needsGit)
		{
			return;
		}

		if (Shell.Exists("git"))
		{
			report.Pass($"{Fmt.Cmd("git")} is installed (needed for git dependencies)");
		}
		else
		{
			report.Fail($"Git dependencies need {Fmt.Cmd("git")}, but it is not installed");
		}
	}

	static void CheckLock(Project project, LockFile lockFile, Report report)
	{
		bool hasDependencies = Realms.All.Any(realm => project.Manifest.DepsFor(realm).Count > 0) ||
			project.Manifest.ImportRelative.Count > 0;

		if (!hasDependencies)
		{
			return;
		}

		if (!File.Exists(project.LockPath))
		{
			report.Fail($"{Fmt.File(LockFile.FileName)} is missing. Run {Fmt.Cmd("crater install")}.");
			return;
		}

		int problems = 0;

		foreach (Realm realm in Realms.All)
		{
			Dictionary<string, LockedPackage> locked = lockFile.For(realm)
				.GroupBy(package => package.Name)
				.ToDictionary(
					group => group.Key,
					group => group
						.OrderByDescending(package => package.Primary)
						.ThenByDescending(package => SemVer.TryParse(package.Version, out SemVer version) ? version : new SemVer(0, 0, 0))
						.First());
			List<DependencySpec> specs = project.Manifest.DepsFor(realm).Select(raw => DependencySpec.Parse(raw)).ToList();
			HashSet<string> overridden = project.Manifest.ParseOverrides().Select(spec => spec.FullName).ToHashSet();

			if (realm == RelativeRealm(project))
			{
				specs.AddRange(project.Manifest.ImportRelative.Select(raw => DependencySpec.Parse(raw, $"import_relative in {Manifest.FileName}")));
			}

			foreach (DependencySpec spec in specs)
			{
				if (!locked.TryGetValue(spec.FullName, out LockedPackage? package) || !package.Direct)
				{
					report.Fail($"{Fmt.Pkg(spec)} ({realm.Key()}) is not in {Fmt.File(LockFile.FileName)}. Run {Fmt.Cmd("crater install")}.");
					problems++;
					continue;
				}

				bool matches = spec.Source is not null ||
					overridden.Contains(spec.FullName) ||
					(SemVer.TryParse(package.Version, out SemVer version) && spec.Req.Matches(version));

				if (!matches)
				{
					report.Fail($"{Fmt.Pkg(spec)} ({realm.Key()}) is locked at {Fmt.Val(package.Version)}. Run {Fmt.Cmd("crater install")}.");
					problems++;
				}
			}

			HashSet<string> declared = specs.Select(spec => spec.FullName).ToHashSet();

			foreach (LockedPackage package in locked.Values.Where(package => package.Direct && !declared.Contains(package.Name)))
			{
				report.Warn($"{Fmt.Pkg(package.Name)} ({realm.Key()}) is locked but no longer in {Fmt.File(project.Manifest.File)}. Run {Fmt.Cmd("crater install")}.");
				problems++;
			}
		}

		if (problems == 0)
		{
			report.Pass($"{Fmt.File(LockFile.FileName)} matches {Fmt.File(project.Manifest.File)}");
		}
	}

	static Realm RelativeRealm(Project project) =>
		Realms.Luau.FirstOrDefault(realm => !string.IsNullOrWhiteSpace(project.Config.TryFolderFor(realm)), Realm.Client);

	static void CheckFolders(Project project, LockFile lockFile, Report report)
	{
		foreach (Realm realm in Realms.All)
		{
			List<LockedPackage> packages = lockFile.For(realm).ToList();

			if (packages.Count == 0)
			{
				continue;
			}

			string? folderName = project.Config.TryFolderFor(realm);

			if (folderName is null)
			{
				report.Fail($"{Fmt.Val(ProjectConfig.FolderField(realm))} is not set in {Fmt.File(ProjectConfig.FileName)}");
				continue;
			}

			string folder = project.Abs(folderName);
			List<string> missing = [];
			Dictionary<string, string> installed = PackageLayout.ReadMarker(folder);
			HashSet<string> regular = project.Manifest.DepsFor(realm)
				.Select(raw => DependencySpec.Parse(raw).FullName)
				.ToHashSet();
			HashSet<string> relative = realm == RelativeRealm(project)
				? project.Manifest.ImportRelative
					.Select(raw => DependencySpec.Parse(raw, $"import_relative in {Manifest.FileName}").FullName)
					.ToHashSet()
				: [];

			missing.AddRange(installed
				.Where(pair => pair.Key.StartsWith("#copy:", StringComparison.Ordinal) && !Directory.Exists(Path.Combine(folder, pair.Value)))
				.Select(pair => pair.Value));

			foreach (LockedPackage package in packages.Where(package => package.Primary))
			{
				bool present = installed.TryGetValue(package.Id, out string? packageFolder) && Directory.Exists(Path.Combine(folder, packageFolder));

				if (!present)
				{
					missing.Add(package.Id);
				}

				if (!package.Direct || realm == Realm.Skid || (relative.Contains(package.Name) && !regular.Contains(package.Name)))
				{
					continue;
				}

				foreach (string link in package.Links ?? [package.ShortName])
				{
					if (!File.Exists(Path.Combine(folder, link + ".luau")) && !Directory.Exists(Path.Combine(folder, link)))
					{
						missing.Add(link);
					}
				}
			}

			if (missing.Count == 0)
			{
				report.Pass($"{Fmt.File(folderName + "/")} has {Fmt.Plural(packages.Count(package => package.Primary), "package", "packages")}");
			}
			else
			{
				report.Fail($"{Fmt.File(folderName + "/")} is missing {string.Join(", ", missing.Take(5))}. Run {Fmt.Cmd("crater install")}.");
			}
		}
	}

	static void CheckSkid(Project project, Report report)
	{
		List<string> unknown = CraterFile.UnknownKeys(File.ReadAllText(project.ManifestPath), project.ManifestPath);

		if (unknown.Count > 0)
		{
			report.Warn($"{Fmt.File(project.Manifest.File)} has settings crater does not know: {string.Join(", ", unknown.Select(key => Fmt.Val(key)))}");
		}

		if (Shell.FindOnPath(BuildCommand.Compiler) is not null)
		{
			report.Pass($"{Fmt.Cmd(BuildCommand.Compiler)} is installed");
		}
		else
		{
			report.Fail($"{Fmt.Cmd(BuildCommand.Compiler)} is not on PATH. {BuildCommand.InstallHint}");
		}
	}

	static void CheckLuauRc(Project project, LockFile lockFile, Report report)
	{
		if (!project.Config.OnInstallUpdateLuaurc)
		{
			return;
		}

		string shown = LuauRc.RelativePath(project);
		JsonObject root = Json.ReadObject(LuauRc.PathIn(project));
		JsonObject? aliases = root["aliases"] as JsonObject;

		foreach ((Realm realm, string folder) in project.Config.ConfiguredFolders())
		{
			if (!lockFile.For(realm).Any())
			{
				continue;
			}

			string alias = project.Config.AliasFor(realm, folder);
			string? value = aliases?[alias]?.GetValue<string>();

			if (value == LuauRc.AliasValue(project, folder))
			{
				report.Pass($"{Fmt.File(shown)} alias {Fmt.Val("@" + alias)} points to {Fmt.File(folder)}");
			}
			else
			{
				report.Warn($"{Fmt.File(shown)} has no alias {Fmt.Val("@" + alias)} for {Fmt.File(folder)}. Run {Fmt.Cmd("crater install")}.");
			}
		}
	}

	static void CheckLocalSources(Project project, List<DependencySpec> specs, Report report)
	{
		List<DependencySpec> local = specs
			.Concat(project.Manifest.ParseOverrides())
			.Where(spec => spec.Source?.Kind == SourceKind.Path)
			.ToList();

		if (local.Count == 0)
		{
			return;
		}

		List<string> missing = local
			.Where(spec => !Directory.Exists(Path.GetFullPath(Path.Combine(project.Directory, spec.Source!.Location))))
			.Select(spec => $"{Fmt.Pkg(spec.FullName)} ({Fmt.File(spec.Source!.Location)})")
			.ToList();

		if (missing.Count == 0)
		{
			report.Pass($"{Fmt.Plural(local.Count, "local dependency folder exists", "local dependency folders exist")}");
		}
		else
		{
			report.Fail($"Local dependencies point to folders that do not exist: {string.Join(", ", missing)}. Fix the path in {Fmt.File(project.Manifest.File)}.");
		}
	}

	static void CheckLeftovers(Project project, Report report)
	{
		if (Directory.Exists(Installer.StagingPath(project)))
		{
			report.Warn($"{Fmt.File(Installer.StagingFolder)} is left by an install that was interrupted. Delete it, or run {Fmt.Cmd("crater install")}, which removes it.");
		}
	}

	static void CheckVsCode(Project project, Report report)
	{
		string path = VsCodeSettings.PathIn(project);

		if (!File.Exists(path))
		{
			return;
		}

		JsonObject settings = Json.ReadObject(path);
		List<string> files = DefinitionEntries(settings[VsCodeSettings.Key])
			.Concat(DefinitionEntries(settings[VsCodeSettings.LunautKey]))
			.Where(file => !file.Contains('*'))
			.Distinct()
			.ToList();

		if (files.Count == 0)
		{
			return;
		}

		List<string> prefixes = Layout.ManagedPrefixes(project).ToList();
		List<string> broken = files.Where(file => file.Length > 0 && !File.Exists(DefinitionPath(project, file))).ToList();
		List<string> fromPackages = broken.Where(file => prefixes.Any(prefix => file.Replace('\\', '/').StartsWith(prefix, StringComparison.OrdinalIgnoreCase))).ToList();
		List<string> own = broken.Except(fromPackages).ToList();

		if (fromPackages.Count > 0)
		{
			report.Warn($"VS Code points to missing package definition files: {string.Join(", ", fromPackages.Take(3))}. Run {Fmt.Cmd("crater install")}.");
		}

		if (own.Count > 0)
		{
			report.Warn($"VS Code points to definition files that do not exist: {string.Join(", ", own.Take(3))}. Fix or remove them in {Fmt.File(".vscode/settings.json")} ({Fmt.Val(VsCodeSettings.Key)} or {Fmt.Val(VsCodeSettings.LunautKey)}).");
		}

		if (broken.Count == 0)
		{
			report.Pass($"VS Code definition files exist");
		}
	}

	static IEnumerable<string> DefinitionEntries(JsonNode? node)
	{
		return node switch
		{
			JsonArray list => list.Select(item => item switch
			{
				JsonObject entry => entry["path"] is JsonValue value && value.TryGetValue(out string? file) ? file : "",
				JsonValue value when value.TryGetValue(out string? file) => file,
				_ => "",
			}),
			JsonObject map => map.Select(pair => pair.Value is JsonValue value && value.TryGetValue(out string? file) ? file : ""),
			_ => [],
		};
	}

	static string DefinitionPath(Project project, string file)
	{
		string expanded = file.Replace("${workspaceFolder}", project.Directory).Replace("${workspaceRoot}", project.Directory);

		return Path.GetFullPath(Path.Combine(project.Directory, expanded));
	}

	static void CheckRojo(Project project, LockFile lockFile, Report report)
	{
		string path = Path.Combine(project.Directory, "default.project.json");

		if (!File.Exists(path))
		{
			return;
		}

		string text = File.ReadAllText(path).Replace('\\', '/');

		foreach ((Realm realm, string folder) in project.Config.ConfiguredFolders())
		{
			if (!lockFile.For(realm).Any())
			{
				continue;
			}

			bool mapped = text.Contains($"\"{folder}\"") || text.Contains($"\"./{folder}\"");

			if (mapped)
			{
				report.Pass($"Rojo maps {Fmt.File(folder)}");
			}
			else
			{
				report.Warn($"{Fmt.File("default.project.json")} does not map {Fmt.File(folder)} with {Fmt.Val("$path")}, Roblox will not see these packages");
			}
		}
	}

	static void CheckWorkspace(Project project, Report report)
	{
		if (project.Workspace is null)
		{
			return;
		}

		report.Pass($"Workspace with {Fmt.Plural(project.Workspace.Members.Count, "member", "members")} at {Fmt.File(project.Workspace.Root)}");
	}
}
