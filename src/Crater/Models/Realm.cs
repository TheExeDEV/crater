using Crater.Util;

namespace Crater.Models;

public enum Realm
{
	Client,
	Server,
	Develop,
	Skid,
}

public static class Realms
{
	public static readonly Realm[] Luau = [Realm.Client, Realm.Server, Realm.Develop];

	public static readonly Realm[] All = [.. Luau, Realm.Skid];

	public static string Key(this Realm realm) => realm switch
	{
		Realm.Client => "client",
		Realm.Server => "server",
		Realm.Skid => "skid",
		_ => "develop",
	};

	public static string ManifestField(this Realm realm) => "import_" + realm.Key();

	public static string FieldLabel(this Realm realm) => realm == Realm.Skid ? CraterFile.DependenciesTable : realm.ManifestField();

	public static Realm ParseKey(string key) => key switch
	{
		"client" => Realm.Client,
		"server" => Realm.Server,
		"develop" => Realm.Develop,
		"skid" => Realm.Skid,
		_ => throw new CraterException($"Unknown realm {Fmt.Val(key)}"),
	};
}
