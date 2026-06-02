namespace Plumb.AzureDevOps.Api.Versioning;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;

/// <summary>Whether a call reads or mutates. The probe never writes by default.</summary>
public enum CallKind
{
    Read,
    Write,
}

/// <summary>
/// One callable endpoint: how to recognise it on the wire and which api-versions
/// are worth trying against it.
/// </summary>
/// <param name="Id">Stable identifier, e.g. <c>variablegroups.list</c>.</param>
/// <param name="Area">Resource area, the unit <c>OPTIONS /_apis/{area}</c> reports on.</param>
/// <param name="ResourceName">
/// Resource name as <c>OPTIONS</c> reports it. Tier 1 matches on (area, resource)
/// rather than on the route template: OPTIONS lists one entry per resource with
/// optional route segments, so a collection pattern and an item pattern cannot
/// both match the single template it returns.
/// </param>
/// <param name="Method">HTTP method. Part of the key — see the remarks on <see cref="EndpointManifest"/>.</param>
/// <param name="PathPattern">Regex matching the request path, anchored at the end.</param>
/// <param name="Kind">Read or write.</param>
/// <param name="Versions">Candidate versions, highest preference first.</param>
public sealed record EndpointSpec(
    string Id,
    string Area,
    string ResourceName,
    HttpMethod Method,
    string PathPattern,
    CallKind Kind,
    IReadOnlyList<string> Versions)
{
    private readonly Regex matcher = new(PathPattern, RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>The version to use until the probe (F3) supplies a negotiated one.</summary>
    public string PreferredVersion => this.Versions[0];

    public bool Matches(HttpMethod method, string path)
        => this.Method == method && this.matcher.IsMatch(path);
}

/// <summary>
/// The single source of truth for which api-version each call is issued at.
/// </summary>
/// <remarks>
/// <para>
/// <b>Keyed on (route, method), not on resource name.</b> Measured against a live
/// Azure DevOps Server on 2026-08-30: <c>variablegroups</c> is exposed on two
/// routes with different floors — the project-scoped route from 3.1, the
/// organisation-scoped one only from 5.2. the prior toolset created through the
/// organisation-scoped route and updated through the project-scoped one, so a
/// single negotiated version per resource would pick a version the chosen route
/// rejects.
/// </para>
/// <para>
/// Adding an endpoint here adds it to the probe too. There is deliberately no
/// second list to keep in step.
/// </para>
/// </remarks>
public static class EndpointManifest
{
    /// <summary>
    /// Every endpoint the client calls. Versions are ordered most-preferred
    /// first; the live server reports <c>releasedVersion 7.1</c> for all of
    /// these, with <c>maxVersion 7.2</c> unreleased.
    /// </summary>
    public static readonly IReadOnlyList<EndpointSpec> All =
    [
        new("variablegroups.list", "distributedtask", "variablegroups", HttpMethod.Get,
            @"/_apis/distributedtask/variablegroups/?$", CallKind.Read,
            ["7.1", "6.0", "5.1-preview.1"]),

        new("variablegroups.get", "distributedtask", "variablegroups", HttpMethod.Get,
            @"/_apis/distributedtask/variablegroups/[^/]+$", CallKind.Read,
            ["7.1", "6.0", "5.1-preview.1"]),

        // Organisation-scoped route: floor is 5.2 on the measured server, so the
        // 5.1-preview.1 that works for the project-scoped update is not valid here.
        new("variablegroups.create", "distributedtask", "variablegroups", HttpMethod.Post,
            @"/_apis/distributedtask/variablegroups/?$", CallKind.Write,
            ["7.1", "6.1-preview.2"]),

        // Project-scoped route: floor is 3.1.
        //
        // Deliberately pinned to 5.1-preview.1 rather than the 7.1 this server
        // released. Measured 2026-08-30: at 7.1 the same request body is rejected
        // with "Project information name is not valid for variable group",
        // because 7.1 requires variableGroupProjectReferences and
        // VariableGroupUpdate does not carry it. At 5.1-preview.1 the identical
        // body returns 200.
        //
        // This is schema drift in the request direction, and it is why the
        // highest supported version is not automatically the right one: a version
        // the server accepts is useless if our own model cannot satisfy it.
        // Move 7.1 to the front once VariableGroupUpdate carries the references.
        new("variablegroups.update", "distributedtask", "variablegroups", HttpMethod.Put,
            @"/_apis/distributedtask/variablegroups/[^/]+$", CallKind.Write,
            ["5.1-preview.1", "6.0", "7.1"]),

        new("projects.list", "core", "projects", HttpMethod.Get,
            @"/_apis/projects/?$", CallKind.Read,
            ["7.1", "6.0", "1.0"]),

        new("git.repositories.list", "git", "repositories", HttpMethod.Get,
            @"/_apis/git/repositories/?$", CallKind.Read,
            ["7.1", "6.0", "1.0"]),

        new("git.repositories.get", "git", "repositories", HttpMethod.Get,
            @"/_apis/git/repositories/[^/]+$", CallKind.Read,
            ["7.1", "6.0", "1.0"]),

        new("git.refs.list", "git", "refs", HttpMethod.Get,
            @"/_apis/git/repositories/[^/]+/refs/?$", CallKind.Read,
            ["7.1", "6.0"]),

        new("git.tags.get", "git", "annotatedtags", HttpMethod.Get,
            @"/_apis/git/repositories/[^/]+/annotatedtags/[^/]+$", CallKind.Read,
            ["7.1", "6.0"]),

        new("git.commits.list", "git", "commits", HttpMethod.Get,
            @"/_apis/git/repositories/[^/]+/commits/?$", CallKind.Read,
            ["7.1", "6.0"]),

        new("wit.workitems.list", "wit", "workItems", HttpMethod.Get,
            @"/_apis/wit/workitems/?$", CallKind.Read,
            ["7.1", "6.0"]),

        new("wit.workitems.get", "wit", "workItems", HttpMethod.Get,
            @"/_apis/wit/workitems/\d+$", CallKind.Read,
            ["7.1", "6.0"]),
    ];

    /// <summary>
    /// Finds the spec for a request, or <see langword="null"/> if the manifest
    /// does not describe it.
    /// </summary>
    /// <remarks>
    /// Longest pattern first, so <c>variablegroups/{id}</c> is preferred over the
    /// collection route it would otherwise both match.
    /// </remarks>
    public static EndpointSpec? Find(HttpMethod method, string path)
        => All.Where(spec => spec.Matches(method, path))
              .OrderByDescending(spec => spec.PathPattern.Length)
              .FirstOrDefault();
}
