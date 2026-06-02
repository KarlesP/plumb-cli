namespace Plumb.AzureDevOps.Api.Models;

using System.Text.RegularExpressions;

using Plumb.AzureDevOps.Api.Enums;

public record ReleaseTagDetails(string TagName, string Change, string TagId, DateTime Date)
{
  private static readonly Regex ReleaseMatch = new Regex(
    @"refs\/tags\/release-(?<Date>\d{4}\.\d{2}\.\d{2})-(?<ChangeId>C\d+?)$",
    RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture);

  public static explicit operator ReleaseTagDetails?(GitRef value)
  {
    var match = ReleaseMatch.Match(value.Name);

    return match.Success
      ? new ReleaseTagDetails(
        value.Name,
        match.Groups["ChangeId"].Value,
        value.ObjectId,
        DateTime.Parse(match.Groups["Date"].Value))
      : null;
  }
}

public record GitRef(string Name, string ObjectId, Uri Url, string PeeledObjectId);

public record GitAnnotatedTag(
  string Message,
  string Name,
  string ObjectId,
  GitUserDate TaggedBy,
  GitObject TaggedObject,
  Uri Url);

public record GitObject(string ObjectId, GitObjectType ObjectType);

public record GitUserDate(DateTimeOffset Date, string Email, string Name, Uri ImageUrl);

public record ResourceRef(long Id, Uri Url);

public record GitCommitRef(
  string CommitId,
  string Comment,
  Uri RemoteUrl,
  GitUserDate Author,
  ResourceRef[] WorkItems);
