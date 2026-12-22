using System.Text.Json.Nodes;
using Crater.Cli;
using Crater.Core;
using Crater.Models;
using Crater.Util;
using Crater.Versioning;

namespace Crater.Commands;

public static class InstallCommands
{
	public static async Task InstallAsync(Args args)
	{
		List<Project> projects = Common.TargetProjects(args);

		foreach (Project project in projects)
		{
			Common.Heading(project, projects.Count);

			await new Installer(project, Common.PrompterFor(project, args), args.Has("locked")).InstallAsync(update: null);
			await ToolCommand.InstallAllAsync(project.Manifest, announce: false);
		}
	}

	public static async Task UpdateAsync(Args args)
	{
		if (args.Has("i", "interactive"))
		{
			await InteractiveUpdate.RunAsync(Common.LoadProject(), args);
			return;
		}

		List<Project> projects = Common.TargetProjects(args);

		foreach (Project project in projects)
		{
			Common.Heading(project, projects.Count);

			HashSet<string> names = ResolveNames(project, args.Positional, allowUnknown: projects.Count > 1);

			await new Installer(project, Common.PrompterFor(project, args)).InstallAsync(names);
		}
	}

	public static async Task AddAsync(Args args)
	{
		bool browse = args.Has("packages-list", "l");

		if (args.Positional.Count == 0 && !browse)
		{
			throw new CraterException(
				$"Usage: {Fmt.Cmd("crater add <scope/name^> [--client|--server|--dev|--relative[=folder]]")}, " +
				$"or {Fmt.Cmd("crater add --packages-list [search]")} to pick from a list");
		}

		Project project = Common.LoadProject();
		Prompter prompt = Common.PrompterFor(project, args);
		Realm? flag = Common.RealmFlag(args, project);
		Realm realm = flag ?? DefaultRealm(project);
		bool interactive = Terminal.CanPrompt && !args.Has("y", "yes");
		bool relative = args.Has("relative");
		List<DependencySpec> specs = [];

		if (browse)
		{
			DependencySpec picked = await AddPicker.PickAsync(project, string.Join(' ', args.Positional)) ?? throw new CraterException("Cancelled.");

			specs.Add(picked);
		}
		else
		{
			foreach (string raw in args.Positional)
			{
				specs.Add(await AddPicker.ChooseRegistryAsync(project, DependencySpec.Parse(raw), interactive));
			}
		}

		List<MonorepositoryPicker.Choice> choices = [];

		foreach (DependencySpec spec in specs)
		{
			if (relative)
			{
				choices.Add(new MonorepositoryPicker.Choice(spec, realm));
				continue;
			}

			List<MonorepositoryPicker.Choice>? expanded = await MonorepositoryPicker.ExpandAsync(project, spec, flag, realm, interactive);

			choices.AddRange(expanded ?? [new MonorepositoryPicker.Choice(spec, realm)]);
		}

		if (project.Manifest.IsSkid)
		{
			choices = choices.Select(choice => choice with { Spec = CraterFile.WithImportName(choice.Spec) }).ToList();
		}

		JsonObject manifest = ManifestEditor.Read(project);

		if (relative && args.Value("relative") is string folder)
		{
			manifest["relative"] = folder;
		}

		foreach (MonorepositoryPicker.Choice choice in choices)
		{
			string field = relative ? "import_relative" : choice.Realm.ManifestField();
			JsonArray list = ManifestEditor.ListFor(manifest, field);

			ManifestEditor.RemoveWhere(list, existing => existing.LinkName.Equals(choice.Spec.LinkName, StringComparison.OrdinalIgnoreCase));
			list.Add(choice.Spec.ToString());
		}

		string names = relative
			? $"{string.Join(", ", choices.Select(choice => Fmt.Pkg(choice.Spec)))} to {Fmt.Val("import_relative")}"
			: string.Join(", ", choices
				.GroupBy(choice => choice.Realm)
				.Select(group => $"{string.Join(", ", group.Select(choice => Fmt.Pkg(choice.Spec)))} to {Fmt.Val(group.Key.FieldLabel())}"));

		if (!prompt.Confirm($"Add {names} in {Fmt.File(project.Manifest.File)}"))
		{
			throw new CraterException("Cancelled.");
		}

		HashSet<string> update = choices.Select(choice => choice.Spec.FullName).ToHashSet();

		await ManifestEditor.SaveAndInstallAsync(project, manifest, updated => new Installer(updated, prompt).InstallAsync(update));
	}

	public static async Task RemoveAsync(Args args)
	{
		if (args.Positional.Count == 0)
		{
			throw new CraterException($"Usage: {Fmt.Cmd("crater remove <scope/name|alias> [--client|--server|--dev|--relative]")}");
		}

		Project project = Common.LoadProject();
		Prompter prompt = Common.PrompterFor(project, args);
		Realm? only = Common.RealmFlag(args, project);

		List<DependencySpec> declared = project.Manifest.AllDependencies().ToList();
		List<string> names = args.Positional.Select(name => ByShortName(declared, name.Trim())).ToList();
		string shown = string.Join(", ", names.Select(name => Fmt.Pkg(name)));
		JsonObject manifest = ManifestEditor.Read(project);
		int removed = 0;

		IEnumerable<string> fields = args.Has("relative")
			? ["import_relative"]
			: Realms.All
				.Where(realm => only is null || realm == only)
				.Select(realm => realm.ManifestField())
				.Concat(only is null ? ["import_relative"] : []);

		foreach (string field in fields)
		{
			if (manifest[field] is not JsonArray list)
			{
				continue;
			}

			foreach (string name in names)
			{
				removed += ManifestEditor.RemoveWhere(list, spec => spec.Matches(name));
			}
		}

		if (removed == 0)
		{
			throw new CraterException($"{shown} not found in {Fmt.File(project.Manifest.File)}.");
		}

		if (!prompt.Confirm($"Remove {shown} from {Fmt.File(project.Manifest.File)}"))
		{
			throw new CraterException("Cancelled.");
		}

		await ManifestEditor.SaveAndInstallAsync(project, manifest, updated => new Installer(updated, prompt).InstallAsync(update: null));
	}

	public static HashSet<string> ResolveNames(Project project, IEnumerable<string> arguments, bool allowUnknown)
	{
		List<DependencySpec> specs = project.Manifest.AllDependencies().ToList();
		HashSet<string> names = [];

		foreach (string argument in arguments)
		{
			string wanted = ByShortName(specs, argument);
			List<string> matched = specs.Where(spec => spec.Matches(wanted)).Select(spec => spec.FullName).ToList();

			if (matched.Count > 0)
			{
				names.UnionWith(matched);
				continue;
			}

			if (!argument.Contains('/') && !allowUnknown)
			{
				throw new CraterException($"{Fmt.Pkg(argument)} is not a dependency name or alias in {Fmt.File(project.Manifest.File)}.");
			}

			names.Add(argument.ToLowerInvariant());
		}

		return names;
	}

	static string ByShortName(List<DependencySpec> specs, string name)
	{
		if (specs.Any(spec => spec.Matches(name)))
		{
			return name;
		}

		List<string> found = specs
			.Where(spec => spec.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
			.Select(spec => spec.FullName)
			.Distinct()
			.ToList();

		if (found.Count > 1)
		{
			throw new CraterException($"{Fmt.Pkg(name)} matches {string.Join(", ", found.Select(item => Fmt.Pkg(item)))}. Use the full name.");
		}

		return found.Count == 1 ? found[0] : name;
	}

	static Realm DefaultRealm(Project project)
	{
		if (project.Manifest.IsSkid)
		{
			return Realm.Skid;
		}

		return project.Manifest.ImportTo == "server" ? Realm.Server : Realm.Client;
	}
}
