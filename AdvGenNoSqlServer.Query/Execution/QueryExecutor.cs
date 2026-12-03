// Copyright (c) 2026 AdvanGeneration Pty. Ltd.
// Licensed under the MIT License.
// See LICENSE.txt for license information.

using System.Diagnostics;
using System.Text.Json;
using AdvGenNoSqlServer.Core.Abstractions;
using AdvGenNoSqlServer.Core.Models;
using AdvGenNoSqlServer.Query.Filtering;
using AdvGenNoSqlServer.Query.Models;
using AdvGenNoSqlServer.Query.Profiling;
using AdvGenNoSqlServer.Query.QueryAnalysis;
using AdvGenNoSqlServer.Storage;
using AdvGenNoSqlServer.Storage.Indexing;

namespace AdvGenNoSqlServer.Query.Execution;

/// <summary>
/// Implementation of the query executor that runs queries against the document store
/// </summary>
public class QueryExecutor : IQueryExecutor
{
    private readonly IDocumentStore _documentStore;
    private readonly IFilterEngine _filterEngine;
    private readonly IndexManager? _indexManager;
    private readonly IQueryProfiler? _profiler;

    /// <summary>
    /// Creates a new QueryExecutor
    /// </summary>
    public QueryExecutor(IDocumentStore documentStore, IFilterEngine filterEngine, IndexManager? indexManager = null)
        : this(documentStore, filterEngine, indexManager, null)
    {
    }

    /// <summary>
    /// Creates a new QueryExecutor with profiling support
    /// </summary>
    public QueryExecutor(IDocumentStore documentStore, IFilterEngine filterEngine, IndexManager? indexManager, IQueryProfiler? profiler)
    {
        _documentStore = documentStore ?? throw new ArgumentNullException(nameof(documentStore));
        _filterEngine = filterEngine ?? throw new ArgumentNullException(nameof(filterEngine));
        _indexManager = indexManager;
        _profiler = profiler;
    }

    /// <inheritdoc />
    public async Task<QueryResult> ExecuteAsync(Query.Models.Query query, CancellationToken cancellationToken = default)
    {
        var stopwatch = Stopwatch.StartNew();
        long documentsExamined = 0;
        bool usedIndex = false;
        string? indexName = null;

        try
        {
            // Get candidate documents using index if available
            var candidateIds = await GetCandidateDocumentIdsAsync(query);

            // Fetch documents
            IEnumerable<Document> documents;
            if (candidateIds != null)
            {
                // Use index results
                documents = await _documentStore.GetManyAsync(query.CollectionName, candidateIds);
                usedIndex = true;
                var indexInfo = GetIndexUsageInfo(query);
                indexName = indexInfo.IndexName;
            }
            else
            {
                // Full collection scan
                documents = await _documentStore.GetAllAsync(query.CollectionName);
            }

            // Apply filters
            var filtered = _filterEngine.Filter(documents, query.Filter).ToList();
            documentsExamined = filtered.Count;
            var totalCount = filtered.Count;

            // Apply sorting
            if (query.Sort != null && query.Sort.Count > 0)
            {
                filtered = ApplySorting(filtered, query.Sort);
            }

            // Apply pagination
            var skip = query.Options?.Skip ?? 0;
            var limit = query.Options?.Limit;

            if (skip > 0)
            {
                filtered = filtered.Skip(skip).ToList();
            }

            if (limit.HasValue)
            {
                filtered = filtered.Take(limit.Value).ToList();
            }

            // Apply projection if specified
            if (query.Projection != null && query.Projection.Count > 0)
            {
                filtered = ApplyProjection(filtered, query.Projection);
            }

            stopwatch.Stop();

            var result = new QueryResult
            {
                Documents = filtered,
                TotalCount = query.Options?.IncludeTotalCount == true ? totalCount : filtered.Count,
                Skipped = skip,
                ExecutionTimeMs = stopwatch.ElapsedMilliseconds,
                Success = true
            };

            // Record query profile
            RecordQueryProfile(query, stopwatch.ElapsedMilliseconds, documentsExamined, 
                filtered.Count, usedIndex, indexName);

            return result;
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            var failureResult = QueryResult.FailureResult(ex.Message);
            failureResult.ExecutionTimeMs = stopwatch.ElapsedMilliseconds;
            
            // Record failed query profile
            RecordQueryProfile(query, stopwatch.ElapsedMilliseconds, documentsExamined, 
                0, usedIndex, indexName, ex.Message);
            
            return failureResult;
        }
    }

    /// <inheritdoc />
    public async Task<long> CountAsync(Query.Models.Query query, CancellationToken cancellationToken = default)
    {
        // Get candidate documents using index if available
        var candidateIds = await GetCandidateDocumentIdsAsync(query);

        // Fetch documents
        IEnumerable<Document> documents;
        if (candidateIds != null)
        {
            documents = await _documentStore.GetManyAsync(query.CollectionName, candidateIds);
        }
        else
        {
            documents = await _documentStore.GetAllAsync(query.CollectionName);
        }

        // Apply filters and count
        return _filterEngine.Filter(documents, query.Filter).LongCount();
    }

    /// <inheritdoc />
    public async Task<bool> ExistsAsync(Query.Models.Query query, CancellationToken cancellationToken = default)
    {
        // Check cancellation
        cancellationToken.ThrowIfCancellationRequested();

        // If filter is empty/null, we just need to check if the collection has any documents
        if (query.Filter == null || query.Filter.Conditions.Count == 0)
        {
            // Fast path: Just check if the collection has any documents
            return await _documentStore.CountAsync(query.CollectionName) > 0;
        }

        // Get candidate documents using index if available
        var candidateIds = await GetCandidateDocumentIdsAsync(query);

        // Fetch documents
        IEnumerable<Document> documents;
        if (candidateIds != null)
        {
            // If index returned an empty list of candidates, it definitely doesn't exist
            if (candidateIds.Count == 0) return false;

            documents = await _documentStore.GetManyAsync(query.CollectionName, candidateIds);
        }
        else
        {
            documents = await _documentStore.GetAllAsync(query.CollectionName);
        }

        cancellationToken.ThrowIfCancellationRequested();

        // Check for existence instead of evaluating full count
        // Using Any() short-circuits evaluation in best case from O(N) to O(1)
        return _filterEngine.Filter(documents, query.Filter).Any();
    }

    /// <inheritdoc />
    public Task<QueryStats> ExplainAsync(Query.Models.Query query)
    {
        var stats = new QueryStats();

        // Determine if an index can be used
        var indexInfo = GetIndexUsageInfo(query);
        stats.IndexUsed = indexInfo.CanUseIndex;
        stats.IndexName = indexInfo.IndexName;

        var stages = new List<QueryPlanStage>();

        // Collection scan or index scan stage
        if (indexInfo.CanUseIndex)
        {
            stages.Add(new QueryPlanStage
            {
                StageName = "IndexScan",
                Details = new Dictionary<string, object>
                {
                    ["IndexName"] = indexInfo.IndexName!,
                    ["Field"] = indexInfo.Field!
                }
            });
        }
        else
        {
            stages.Add(new QueryPlanStage
            {
                StageName = "CollectionScan",
                Details = new Dictionary<string, object>
                {
                    ["Collection"] = query.CollectionName
                }
            });
        }

        // Filter stage if there are non-indexed conditions
        if (query.Filter != null && query.Filter.Conditions.Count > 0)
        {
            stages.Add(new QueryPlanStage
            {
                StageName = "Filter",
                Details = new Dictionary<string, object>
                {
                    ["FilterConditions"] = query.Filter.Conditions.Count
                }
            });
        }

        // Sort stage
        if (query.Sort != null && query.Sort.Count > 0)
        {
            stages.Add(new QueryPlanStage
            {
                StageName = "Sort",
                Details = new Dictionary<string, object>
                {
                    ["SortFields"] = query.Sort.Select(s => s.FieldName).ToList()
                }
            });
        }

        // Skip stage
        if (query.Options?.Skip > 0)
        {
            stages.Add(new QueryPlanStage
            {
                StageName = "Skip",
                Details = new Dictionary<string, object>
                {
                    ["Skip"] = query.Options.Skip.Value
                }
            });
        }

        // Limit stage
        if (query.Options?.Limit.HasValue == true)
        {
            stages.Add(new QueryPlanStage
            {
                StageName = "Limit",
                Details = new Dictionary<string, object>
                {
                    ["Limit"] = query.Options.Limit.Value
                }
            });
        }

        // Projection stage
        if (query.Projection != null && query.Projection.Count > 0)
        {
            stages.Add(new QueryPlanStage
            {
                StageName = "Project",
                Details = new Dictionary<string, object>
                {
                    ["ProjectionFields"] = query.Projection.Keys.ToList(),
                    ["ProjectionType"] = query.Projection.Values.Any(v => v) ? "Inclusion" : "Exclusion"
                }
            });
        }

        stats.ExecutionPlan = stages;
        return Task.FromResult(stats);
    }

    private async Task<List<string>?> GetCandidateDocumentIdsAsync(Query.Models.Query query)
    {
        if (_indexManager == null || query.Filter == null)
            return null;

        // Try to use index for equality conditions
        foreach (var condition in query.Filter.Conditions)
        {
            if (condition.Key.StartsWith('$'))
                continue; // Logical operators not supported for index lookup yet

            // Check if it's a simple equality condition
            if (condition.Value is not Dictionary<string, object>)
            {
                // Simple equality - check for index
                var index = FindIndexForField(query.CollectionName, condition.Key);
                if (index != null)
                {
                    return await QueryIndexAsync(index, condition.Value);
                }
            }
            else if (condition.Value is Dictionary<string, object> operators)
            {
                // Check for operators that can use index
                if (operators.ContainsKey("$eq"))
                {
                    var index = FindIndexForField(query.CollectionName, condition.Key);
                    if (index != null)
                    {
                        return await QueryIndexAsync(index, operators["$eq"]);
                    }
                }
            }
        }

        return null;
    }

    private object? FindIndexForField(string collectionName, string fieldName)
    {
        if (_indexManager == null)
            return null;

        // Try different key types - start with string
        var stringIndex = _indexManager.GetIndex<string>(collectionName, fieldName);
        if (stringIndex != null)
            return stringIndex;

        var intIndex = _indexManager.GetIndex<int>(collectionName, fieldName);
        if (intIndex != null)
            return intIndex;

        var longIndex = _indexManager.GetIndex<long>(collectionName, fieldName);
        if (longIndex != null)
            return longIndex;

        var doubleIndex = _indexManager.GetIndex<double>(collectionName, fieldName);
        if (doubleIndex != null)
            return doubleIndex;

        var dateTimeIndex = _indexManager.GetIndex<DateTime>(collectionName, fieldName);
        if (dateTimeIndex != null)
            return dateTimeIndex;

        return null;
    }

    private static Task<List<string>> QueryIndexAsync(object index, object value)
    {
        var documentIds = new List<string>();

        // Use reflection to call the appropriate generic method
        var indexType = index.GetType();
        var keyType = indexType.GetGenericArguments()[0];

        try
        {
            var convertedValue = Convert.ChangeType(value, keyType);
            var tryGetValueMethod = indexType.GetMethod("TryGetValue", new[] { keyType, typeof(string).MakeByRefType() });

            if (tryGetValueMethod != null)
            {
                var parameters = new object?[] { convertedValue, null };
                var result = (bool)tryGetValueMethod.Invoke(index, parameters)!;

                if (result && parameters[1] != null)
                {
                    documentIds.Add((string)parameters[1]!);
                }
            }

            // Also try GetValues for non-unique indexes
            var getValuesMethod = indexType.GetMethod("GetValues", new[] { keyType });
            if (getValuesMethod != null)
            {
                var values = getValuesMethod.Invoke(index, new[] { convertedValue }) as IEnumerable<string>;
                if (values != null)
                {
                    documentIds.AddRange(values);
                }
            }
        }
        catch
        {
            // Type conversion failed, ignore this index
        }

        return Task.FromResult(documentIds);
    }

    private (bool CanUseIndex, string? IndexName, string? Field) GetIndexUsageInfo(Query.Models.Query query)
    {
        if (_indexManager == null || query.Filter == null)
            return (false, null, null);

        foreach (var condition in query.Filter.Conditions)
        {
            if (condition.Key.StartsWith('$'))
                continue;

            if (_indexManager.HasIndex(query.CollectionName, condition.Key))
            {
                return (true, $"{query.CollectionName}_{condition.Key}_idx", condition.Key);
            }
        }

        return (false, null, null);
    }

    private List<Document> ApplySorting(List<Document> documents, List<SortField> sortFields)
    {
        IOrderedEnumerable<Document>? ordered = null;

        for (int i = 0; i < sortFields.Count; i++)
        {
            var sortField = sortFields[i];
            var fieldName = sortField.FieldName;
            var direction = sortField.Direction;

            if (i == 0)
            {
                ordered = direction == SortDirection.Ascending
                    ? documents.OrderBy(d => GetFieldForSorting(d, fieldName))
                    : documents.OrderByDescending(d => GetFieldForSorting(d, fieldName));
            }
            else
            {
                ordered = direction == SortDirection.Ascending
                    ? ordered!.ThenBy(d => GetFieldForSorting(d, fieldName))
                    : ordered!.ThenByDescending(d => GetFieldForSorting(d, fieldName));
            }
        }

        return ordered?.ToList() ?? documents;
    }

    private object? GetFieldForSorting(Document document, string fieldName)
    {
        var value = _filterEngine.GetFieldValue(document, fieldName);
        return value ?? string.Empty; // Null values sort to the end
    }

    private List<Document> ApplyProjection(List<Document> documents, Dictionary<string, bool> projection)
    {
        // Determine if this is an inclusion or exclusion projection
        var isInclusion = projection.Values.Any(v => v);

        if (!isInclusion)
        {
            // Exclusion projection - exclude specified fields (dotted paths remove nested fields)
            var fieldsToExclude = projection.Where(p => !p.Value).Select(p => p.Key).ToList();
            foreach (var doc in documents)
            {
                if (doc.Data != null)
                {
                    foreach (var field in fieldsToExclude)
                    {
                        RemoveFieldPath(doc.Data, field);
                    }
                }
            }
        }
        else
        {
            // Inclusion projection - include only specified fields + _id
            // OPTIMIZATION: Use HashSet for O(1) Contains lookups to drastically improve performance
            // when projecting documents with many properties across large result sets.
            var fieldsToInclude = projection.Where(p => p.Value).Select(p => p.Key).ToHashSet();
            
            // Add _id to inclusion by default, unless explicitly excluded (e.g., { _id: false })
            var idExplicitlyExcluded = projection.TryGetValue("_id", out var idValue) && !idValue;
            if (!idExplicitlyExcluded)
            {
                fieldsToInclude.Add("_id");
            }

            var hasNestedPaths = fieldsToInclude.Any(f => f.Contains('.'));

            foreach (var doc in documents)
            {
                if (doc.Data != null)
                {
                    // Add _id to data dictionary if it's being included
                    if (!idExplicitlyExcluded)
                    {
                        doc.Data["_id"] = doc.Id;
                    }

                    if (hasNestedPaths)
                    {
                        var projected = ProjectFields(doc.Data, fieldsToInclude);
                        doc.Data.Clear();
                        foreach (var kvp in projected)
                        {
                            doc.Data[kvp.Key] = kvp.Value;
                        }
                    }
                    else
                    {
                        var keysToRemove = doc.Data.Keys.Where(k => !fieldsToInclude.Contains(k)).ToList();
                        foreach (var key in keysToRemove)
                        {
                            doc.Data.Remove(key);
                        }
                    }
                }
            }
        }

        return documents;
    }

    private static void RemoveFieldPath(Dictionary<string, object?> data, string fieldPath)
    {
        var dotIndex = fieldPath.IndexOf('.');
        if (dotIndex < 0)
        {
            data.Remove(fieldPath);
            return;
        }

        var root = fieldPath[..dotIndex];
        if (data.TryGetValue(root, out var value) && value is Dictionary<string, object?> nested)
        {
            RemoveFieldPath(nested, fieldPath[(dotIndex + 1)..]);
        }
    }

    private static Dictionary<string, object?> ProjectFields(Dictionary<string, object?> source, HashSet<string> fields)
    {
        var result = new Dictionary<string, object?>();
        var nestedByRoot = new Dictionary<string, HashSet<string>>();

        foreach (var field in fields)
        {
            var dotIndex = field.IndexOf('.');
            if (dotIndex < 0)
            {
                if (source.TryGetValue(field, out var value))
                {
                    result[field] = value;
                }
            }
            else
            {
                var root = field[..dotIndex];
                if (!nestedByRoot.TryGetValue(root, out var subFields))
                {
                    subFields = new HashSet<string>();
                    nestedByRoot[root] = subFields;
                }
                subFields.Add(field[(dotIndex + 1)..]);
            }
        }

        foreach (var (root, subFields) in nestedByRoot)
        {
            // A whole-field inclusion takes precedence over nested paths
            if (result.ContainsKey(root))
                continue;

            if (source.TryGetValue(root, out var value) && value is Dictionary<string, object?> nested)
            {
                var projected = ProjectFields(nested, subFields);
                if (projected.Count > 0)
                {
                    result[root] = projected;
                }
            }
        }

        return result;
    }

    private void RecordQueryProfile(Query.Models.Query query, long durationMs, long documentsExamined, 
        long documentsReturned, bool usedIndex, string? indexName, string? errorMessage = null)
    {
        if (_profiler == null)
            return;

        try
        {
            // Check if this is a slow query
            var isSlowQuery = durationMs > _profiler.Options.SlowQueryThresholdMs;

            // Only record if it's a slow query or we're logging all queries
            if (!isSlowQuery && _profiler.Options.LogOnlySlowQueries)
                return;

            // Build query filter JSON
            JsonElement? queryJson = null;
            if (query.Filter?.Conditions != null)
            {
                var json = JsonSerializer.Serialize(query.Filter.Conditions);
                queryJson = JsonSerializer.Deserialize<JsonElement>(json);
            }

            // Get query plan if enabled
            Models.QueryStats? plan = null;
            if (_profiler.Options.LogQueryPlan)
            {
                plan = ExplainAsync(query).GetAwaiter().GetResult();
            }

            var profile = new QueryProfile
            {
                Collection = query.CollectionName,
                Query = queryJson,
                Plan = plan,
                DurationMs = durationMs,
                DocumentsExamined = documentsExamined,
                DocumentsReturned = documentsReturned,
                UsedIndex = usedIndex,
                IndexUsed = indexName,
                IsSlowQuery = isSlowQuery,
                Metadata = errorMessage != null ? new Dictionary<string, object> { ["Error"] = errorMessage } : null
            };

            _profiler.RecordQuery(profile);
        }
        catch
        {
            // Silently ignore profiling errors to not affect query execution
        }
    }

    /// <inheritdoc />
    public Task<QueryAnalysisResult> ExplainDetailedAsync(
        Models.Query query,
        ExplainVerbosity verbosity = ExplainVerbosity.ExecutionStats,
        CancellationToken cancellationToken = default)
    {
        var analyzer = new QueryPlanAnalyzer(_documentStore, _indexManager);
        return analyzer.AnalyzeAsync(query, verbosity, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<DistinctResult> DistinctAsync(
        string collectionName,
        string fieldName,
        QueryFilter? filter = null,
        CancellationToken cancellationToken = default)
    {
        var stopwatch = Stopwatch.StartNew();

        try
        {
            // Check if collection exists
            var collections = await _documentStore.GetCollectionsAsync();
            if (!collections.Contains(collectionName))
            {
                stopwatch.Stop();
                return DistinctResult.FailureResult(collectionName, fieldName, $"Collection '{collectionName}' not found");
            }

            // Get all documents from the collection
            var documents = await _documentStore.GetAllAsync(collectionName);

            // Apply filter if provided
            if (filter != null)
            {
                documents = _filterEngine.Filter(documents, filter).ToList();
            }

            // Extract distinct values
            var distinctValues = new HashSet<object?>();

            foreach (var document in documents)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var value = _filterEngine.GetFieldValue(document, fieldName);
                distinctValues.Add(value);
            }

            stopwatch.Stop();

            // Convert to list, filtering out null if desired (keeping null as a valid distinct value)
            var valuesList = distinctValues.ToList();

            return DistinctResult.SuccessResult(collectionName, fieldName, valuesList, stopwatch.ElapsedMilliseconds);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            return DistinctResult.FailureResult(collectionName, fieldName, ex.Message);
        }
    }
}
