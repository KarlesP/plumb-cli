namespace Plumb.AzureDevOps.Api.Models;

using System.Text.Json.Serialization;

using Plumb.AzureDevOps.Api.Enums;

public record WorkItem(
  long Id,
  Uri Url,
  WorkItemFields Fields,
  WorkItemRelations[] Relations);

public record WorkItemFields(
  [property: JsonPropertyName("System.Title")]
  string Title,
  [property: JsonPropertyName("System.TeamProject")]
  string TeamProject,
  [property: JsonPropertyName("System.WorkItemType")] [property: JsonConverter(typeof(WorkItemTypeConverter))]
  WorkItemType Type,
  [property: JsonPropertyName("System.AreaPath")]
  string AreaPath,
  [property: JsonPropertyName("System.IterationPath")]
  string IterationPath,
  [property:JsonPropertyName("AB.ALM.TicketId")]
  string? TicketId,
  [property:JsonPropertyName("CustomField.DDE.HPSMID")]
  string? HpsmId,
  [property:JsonPropertyName("CustomField.DDE.PARENTHPSMID")]
  string? ParentHpsmId);

public record WorkItemRelations(
  Uri Url,
  [property: JsonPropertyName("rel")] [property: JsonConverter(typeof(WorkItemRelationTypeConverter))]
  WorkItemRelationType RelationType);
