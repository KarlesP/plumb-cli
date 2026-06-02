namespace Plumb.AzureDevOps.Api;

using System;
using System.Collections.Generic;
using System.Threading.Tasks;

using Plumb.AzureDevOps.Api.Models;

using Refit;

public static class AsyncEnumerableExtensions
{
  public static async IAsyncEnumerable<T> AsStreamingEnumerable<T>(this Func<int, Task<Result<T>>> foo)
  {
    var skip = 0;
    int count;
    do
    {
      var (items, fetchedItems) = await foo(skip);
      count = fetchedItems;
      skip += count;
      foreach (var item in items)
      {
        yield return item;
      }
    }
    while (count > 0);
  }

  public static async Task<List<T>> ToListAsync<T>(
    this IAsyncEnumerable<T> source,
    CancellationToken cancellationToken = default)
  {
    var results = new List<T>();
    await foreach (var item in source.WithCancellation(cancellationToken).ConfigureAwait(false))
    {
      results.Add(item);
    }

    return results;
  }

  public static IEnumerable<TSource> WhereIf<TSource>(
          this IEnumerable<TSource> source,
          bool condition,
          Func<TSource, bool> predicate)
          => condition
              ? source.Where(predicate)
              : source;

  public static async IAsyncEnumerable<T> ToAsyncEnumerable<T>(this List<T> source)
  {
    foreach (var item in source)
    {
      yield return item;
    }
  }

  public static async IAsyncEnumerable<T> Enumerate<T>(Func<string?, Task<ApiResponse<Result<T>>>> func)
  {
    string? token = null;
    bool hasNextPage;
    do
    {
      var response = await func(token);
      if (!response.IsSuccessStatusCode)
      {
        throw response.Error;
      }

      if (response.Content?.Value != null)
      {
        foreach (var result in response.Content.Value)
        {
          yield return result;
        }
      }

      hasNextPage = response.Headers.TryGetValues("x-ms-continuationtoken", out var headers);
      token = headers?.FirstOrDefault();
    }
    while (hasNextPage);
  }
}
