using Crater.Cli;
using Crater.Core;
using Crater.Models;
using Crater.Util;

namespace Crater.Commands;

public static class BuildCommand
{
	public const string Compiler = "skid";
	public const string InstallHint = "Unpack a SkidLang release and add its folder to PATH.";

	const string BuildScript = "build";

	public static async Task<int> RunAsync(Args args)
	{
		Project current = Common.LoadProject();

		if (!current.Manifest.IsSkid)
		{
			return RunScript(current, args);
		}

		List<Project> selected = Select(current, args);
		List<Project> projects = selected.Where(Builds).ToList();

		if (projects.Count == 0)
		{
			ExplainNothing(selected);
			return 0;
		}

		string compiler = Shell.FindOnPath(Compiler)
			?? throw new CraterException($"{Fmt.Cmd(Compiler)} is not installed or not on PATH. {InstallHint}");

		foreach (Project project in projects)
		{
			Common.Heading(project, projects.Count);
			await InstallAsync(project, args);

			int exitCode = Compile(compiler, project, args);

			if (exitCode != 0)
			{
				return exitCode;
			}
		}

		return 0;
	}

	static int RunScript(Project project, Args args)
	{
		if (project.Manifest.Scripts?.GetValueOrDefault(BuildScript) is not string script)
		{
			throw new CraterException(
				$"{Fmt.File(project.Manifest.File)} has no {Fmt.Val(BuildScript)} script. Add {Fmt.Cmd($"\"scripts\": {{ \"{BuildScript}\": \"...\" }}")}, " +
				$"or create a SkidLang project with {Fmt.Cmd("crater init --template skid")}.");
		}

		return ProjectCommands.RunScript(project, script, args.Positional.Concat(args.Passthrough));
	}

	static void ExplainNothing(List<Project> selected)
	{
		List<string> packages = selected
			.Where(project => project.Manifest.Skid is { IsPackage: true })
			.Select(project => Fmt.Pkg(project.Manifest.Name))
			.ToList();

		Out.Info(packages.Count == 0
			? "Nothing to build: the workspace has no projects."
			: $"Nothing to build: {string.Join(", ", packages)} has no program of its own, projects that import it compile its sources.");
	}

	static List<Project> Select(Project current, Args args)
	{
		string? wanted = args.Value("package", "p");
		bool isRoot = current.Manifest.Workspace is { Count: > 0 };

		if (wanted is null && !isRoot && !args.Has("workspace", "w"))
		{
			return [current];
		}

		List<Project> members = Common.WorkspaceProjects(current);

		if (wanted is null)
		{
			return members;
		}

		List<Project> found = members.Where(project => IsNamed(project.Manifest.Name, wanted)).ToList();

		return found.Count switch
		{
			0 => throw new CraterException($"{Fmt.Pkg(wanted)} is not in this workspace. It has {string.Join(", ", members.Select(project => Fmt.Pkg(project.Manifest.Name)))}."),
			1 => found,
			_ => throw new CraterException($"{Fmt.Pkg(wanted)} matches {string.Join(", ", found.Select(project => Fmt.Pkg(project.Manifest.Name)))}. Use the full name."),
		};
	}

	static bool Builds(Project project)
	{
		bool onlyHoldsCrates = project.Manifest.Skid?.Type is null && project.Manifest.Workspace is { Count: > 0 };

		return project.Manifest.Skid is { IsPackage: false } && !onlyHoldsCrates;
	}

	static bool IsNamed(string name, string wanted)
	{
		return name.Equals(wanted, StringComparison.OrdinalIgnoreCase) || name.EndsWith("/" + wanted, StringComparison.OrdinalIgnoreCase);
	}

	static async Task InstallAsync(Project project, Args args)
	{
		if (!InstallState.IsBuildable(project, LockFile.Load(project.LockPath)))
		{
			await new Installer(project, Common.PrompterFor(project, args)).InstallAsync(update: null);
		}
	}

	static int Compile(string compiler, Project project, Args args)
	{
		List<string> arguments = ["build", project.Directory];

		if (args.Has("release"))
		{
			arguments.Add("--release");
		}

		arguments.AddRange(args.Passthrough);
		Out.Step(Fmt.Cmd($"{Compiler} {string.Join(' ', arguments)}"));

		return Shell.RunProgram(compiler, arguments, project.Directory);
	}
}
