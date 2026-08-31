namespace Plumb.CliServices.Parameters;

public class VariableSearchParameters
{
  /// <summary>
  /// Collection (on-premises) or organisation (cloud). <c>required</c> on
  /// purpose: it was previously a plain non-nullable property, and the replace
  /// path built a copy of these parameters without it. Null rendered the Refit
  /// route <c>/{organization}/_apis/projects</c> as <c>/projects</c>, so every
  /// replace 404'd. Now the compiler refuses to construct one without it.
  /// </summary>
  public required string Organization { get; init; }

  public bool ExactMatch { get; init; }

  public string? Query { get; init; }

  public bool? SearchInValues { get; init; }
}
