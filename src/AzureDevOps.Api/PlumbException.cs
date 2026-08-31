namespace Plumb.AzureDevOps.Api;

using System;

/// <summary>
/// Base for every error that is the user's problem rather than a defect: a
/// missing flag, credentials that were not supplied, a server that said no.
/// </summary>
/// <remarks>
/// The top level catches this one type and prints <see cref="Exception.Message"/>
/// as a single line. Catching each derived type separately was the previous
/// approach and it failed the obvious way — a new error type was added, nobody
/// added the matching catch, and the tool answered a missing token with a stack
/// trace. Deriving from this is the only thing a new error type has to remember.
/// </remarks>
public abstract class PlumbException(string message) : Exception(message);
