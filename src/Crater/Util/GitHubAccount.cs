using System.Text.Json.Nodes;

namespace Crater.Util;

public sealed record GitHubAccount(long Id, string Login)
{
	const string PrivateMailHost = "users.noreply.github.com";

	public string PrivateEmail => $"{Id}+{Login}@{PrivateMailHost}";

	public JsonObject ToSignature() => new() { ["name"] = Login, ["email"] = PrivateEmail };
}
