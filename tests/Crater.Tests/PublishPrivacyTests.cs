using System.Text.Json.Nodes;
using Crater.Commands;
using Crater.Util;
using Xunit;

namespace Crater.Tests;

public sealed class PublishPrivacyTests
{
	const string PrivateEmail = "42+SomeOne@users.noreply.github.com";

	[Fact]
	public void PublishCommitsUseThePrivateEmailOfTheAccount()
	{
		JsonObject commit = GitHubPublisher.MakeCommit(new GitHubAccount(42, "SomeOne"), "Publish someone/lib@0.0.1", "tree", "parent");

		foreach (string field in new[] { "author", "committer" })
		{
			Assert.Equal("SomeOne", commit[field]!["name"]!.GetValue<string>());
			Assert.Equal(PrivateEmail, commit[field]!["email"]!.GetValue<string>());
		}
	}

	[Fact]
	public void PublishCommitsKeepTheirContents()
	{
		JsonObject commit = GitHubPublisher.MakeCommit(new GitHubAccount(42, "SomeOne"), "Publish someone/lib@0.0.1", "tree", "parent");

		Assert.Equal("Publish someone/lib@0.0.1", commit["message"]!.GetValue<string>());
		Assert.Equal("tree", commit["tree"]!.GetValue<string>());
		Assert.Equal("parent", Assert.Single(commit["parents"]!.AsArray())!.GetValue<string>());
	}
}
