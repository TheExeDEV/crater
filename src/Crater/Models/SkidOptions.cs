using System.Text.Json.Serialization;
using Crater.Util;

namespace Crater.Models;

public sealed class SkidOptions
{
	public const string Language = "skid";
	public const string DefaultPackagesFolder = "SkidPackages";
	public const string PackageType = "package";
	public const string DefaultType = "exe";

	public static readonly string[] Types = [DefaultType, "dll", "driver", PackageType];

	[JsonPropertyName("type")] public string? Type { get; set; }
	[JsonPropertyName("entry")] public string? Entry { get; set; }
	[JsonPropertyName("output")] public string? Output { get; set; }
	[JsonPropertyName("windowed")] public bool? Windowed { get; set; }
	[JsonPropertyName("bounds_checks")] public bool? BoundsChecks { get; set; }
	[JsonPropertyName("cpu")] public string? Cpu { get; set; }
	[JsonPropertyName("libraries")] public List<string>? Libraries { get; set; }
	[JsonPropertyName("packages")] public string? Packages { get; set; }

	[JsonIgnore] public bool IsPackage => Type == PackageType;

	[JsonIgnore] public string PackagesFolder => string.IsNullOrWhiteSpace(Packages) ? DefaultPackagesFolder : Packages.Trim().Replace('\\', '/').TrimEnd('/');

	public void Validate()
	{
		if (Type is not null && !Types.Contains(Type))
		{
			throw new CraterException($"type = {Fmt.Val(Type)}: expected {string.Join(", ", Types)}.");
		}

		if (PackagesFolder.Length == 0 || PackagesFolder is "." || PackagesFolder.Split('/').Contains("..") || Path.IsPathRooted(PackagesFolder))
		{
			throw new CraterException($"packages = {Fmt.Val(Packages ?? "")}: expected a folder inside the project, for example {Fmt.Val(DefaultPackagesFolder)}.");
		}
	}
}
