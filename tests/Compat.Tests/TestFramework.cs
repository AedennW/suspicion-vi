using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CompatLab.Tests;

[AttributeUsage(AttributeTargets.Method)]
public sealed class FactAttribute : Attribute
{
    public string? Skip { get; set; }
    public string Category { get; set; } = "unit";
}

public sealed class AssertionException : Exception
{
    public AssertionException(string message) : base(message) { }
}

/// <summary>Thrown by a test when the current host cannot meaningfully run it (reported as SKIP, not a pass).</summary>
public sealed class SkipException : Exception
{
    public SkipException(string message) : base(message) { }
}

/// <summary>Minimal assertion library so tests have no external package dependency.</summary>
public static class Assert
{
    public static void True(bool condition, string? message = null)
    {
        if (!condition) throw new AssertionException(message ?? "Expected true, got false.");
    }

    public static void True(bool? condition, string? message = null)
    {
        if (condition != true) throw new AssertionException(message ?? $"Expected true, got {(condition is null ? "null" : "false")}.");
    }

    public static void False(bool condition, string? message = null)
    {
        if (condition) throw new AssertionException(message ?? "Expected false, got true.");
    }

    public static void All<T>(IEnumerable<T> collection, Action<T> action)
    {
        foreach (var item in collection) action(item);
    }

    public static void Contains<T>(IEnumerable<T> collection, Func<T, bool> predicate, string? message = null)
    {
        if (!collection.Any(predicate)) throw new AssertionException(message ?? "Collection did not contain a matching item.");
    }

    public static void Contains(char expected, string? actual)
    {
        if (actual is null || actual.IndexOf(expected) < 0)
            throw new AssertionException($"Expected text to contain '{expected}'. Actual: {Truncate(actual)}");
    }

    public static void Null(object? value, string? message = null)
    {
        if (value is not null) throw new AssertionException(message ?? $"Expected null, got '{value}'.");
    }

    public static void NotNull(object? value, string? message = null)
    {
        if (value is null) throw new AssertionException(message ?? "Expected a non-null value.");
    }

    public static void Equal<T>(T expected, T actual, string? message = null)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new AssertionException((message is null ? string.Empty : message + " — ") + $"Expected: {Format(expected)}; Actual: {Format(actual)}");
    }

    public static void NotEqual<T>(T notExpected, T actual, string? message = null)
    {
        if (EqualityComparer<T>.Default.Equals(notExpected, actual))
            throw new AssertionException((message is null ? string.Empty : message + " — ") + $"Did not expect: {Format(notExpected)}");
    }

    public static void Equal(double expected, double actual, double tolerance, string? message = null)
    {
        if (double.IsNaN(actual) || Math.Abs(expected - actual) > tolerance)
            throw new AssertionException((message is null ? string.Empty : message + " — ") + $"Expected {expected} ± {tolerance}; Actual: {actual}");
    }

    public static void Contains(string expectedSubstring, string? actual, StringComparison comparison = StringComparison.Ordinal)
    {
        if (actual is null || !actual.Contains(expectedSubstring, comparison))
            throw new AssertionException($"Expected text to contain '{expectedSubstring}'. Actual: {Truncate(actual)}");
    }

    public static void DoesNotContain(string unexpectedSubstring, string? actual, StringComparison comparison = StringComparison.Ordinal)
    {
        if (actual is not null && actual.Contains(unexpectedSubstring, comparison))
            throw new AssertionException($"Expected text NOT to contain '{unexpectedSubstring}'. Actual: {Truncate(actual)}");
    }

    public static void SequenceEqual<T>(IEnumerable<T> expected, IEnumerable<T> actual, string? message = null)
    {
        var e = expected.ToList();
        var a = actual.ToList();
        if (e.Count != a.Count)
            throw new AssertionException((message is null ? string.Empty : message + " — ") + $"Sequence length mismatch: expected {e.Count}, actual {a.Count}.");
        for (var i = 0; i < e.Count; i++)
        {
            if (!EqualityComparer<T>.Default.Equals(e[i], a[i]))
                throw new AssertionException((message is null ? string.Empty : message + " — ") + $"Sequence differs at index {i}: expected {Format(e[i])}, actual {Format(a[i])}.");
        }
    }

    public static T Throws<T>(Action action, string? message = null) where T : Exception
    {
        try
        {
            action();
        }
        catch (T ex)
        {
            return ex;
        }
        catch (Exception ex)
        {
            throw new AssertionException((message is null ? string.Empty : message + " — ") + $"Expected {typeof(T).Name}, got {ex.GetType().Name}: {ex.Message}");
        }
        throw new AssertionException((message is null ? string.Empty : message + " — ") + $"Expected {typeof(T).Name}, but no exception was thrown.");
    }

    private static string Format(object? value) => value switch
    {
        null => "null",
        string s => $"\"{s}\"",
        _ => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? "null",
    };

    private static string Truncate(string? text) => text is null ? "null" : text.Length <= 600 ? text : text[..600] + " …";
}

public static class Program
{
    private sealed record TestResult(string Name, bool Passed, bool Skipped, double DurationMs, string? Error);

    public static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        string? filter = null;
        string? jsonPath = null;
        var listOnly = false;
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--list": listOnly = true; break;
                case "--json":
                    if (i + 1 < args.Length) jsonPath = args[++i];
                    break;
                default:
                    if (!args[i].StartsWith("--", StringComparison.Ordinal)) filter = args[i];
                    break;
            }
        }

        var discovered = new List<(Type Type, MethodInfo Method, FactAttribute Fact)>();
        foreach (var type in typeof(Program).Assembly.GetTypes().OrderBy(t => t.FullName, StringComparer.Ordinal))
        {
            foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static).OrderBy(m => m.MetadataToken))
            {
                var fact = method.GetCustomAttribute<FactAttribute>();
                if (fact is null) continue;
                var fullName = $"{type.Name}.{method.Name}";
                if (filter is not null && !fullName.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
                discovered.Add((type, method, fact));
            }
        }

        if (listOnly)
        {
            foreach (var (type, method, _) in discovered) Console.WriteLine($"{type.Name}.{method.Name}");
            Console.WriteLine($"{discovered.Count} test(s) discovered.");
            return 0;
        }

        var results = new List<TestResult>();
        var totalWatch = Stopwatch.StartNew();
        foreach (var (type, method, fact) in discovered)
        {
            var name = $"{type.Name}.{method.Name}";
            if (!string.IsNullOrEmpty(fact.Skip))
            {
                results.Add(new TestResult(name, false, true, 0, fact.Skip));
                Console.WriteLine($"SKIP {name} — {fact.Skip}");
                continue;
            }
            if (method.GetParameters().Length != 0)
            {
                results.Add(new TestResult(name, false, false, 0, "Test methods must be parameterless."));
                Console.WriteLine($"FAIL {name} — test methods must be parameterless");
                continue;
            }

            var watch = Stopwatch.StartNew();
            string? error = null;
            string? runtimeSkip = null;
            try
            {
                method.Invoke(null, null);
            }
            catch (TargetInvocationException tie)
            {
                var inner = tie.InnerException ?? tie;
                if (inner is SkipException skip)
                {
                    runtimeSkip = skip.Message;
                }
                else
                {
                    error = inner is AssertionException
                        ? inner.Message
                        : $"{inner.GetType().Name}: {inner.Message}\n{FirstStackLine(inner.StackTrace)}";
                }
            }
            catch (Exception ex)
            {
                error = $"{ex.GetType().Name}: {ex.Message}";
            }
            watch.Stop();
            if (runtimeSkip is not null)
            {
                results.Add(new TestResult(name, false, true, Math.Round(watch.Elapsed.TotalMilliseconds, 2), runtimeSkip));
                Console.WriteLine($"SKIP {name} — {runtimeSkip}");
                continue;
            }
            var passed = error is null;
            results.Add(new TestResult(name, passed, false, Math.Round(watch.Elapsed.TotalMilliseconds, 2), error));
            if (passed) Console.WriteLine($"PASS {name} ({watch.ElapsedMilliseconds} ms)");
            else Console.WriteLine($"FAIL {name} ({watch.ElapsedMilliseconds} ms)\n     {error}");
        }

        totalWatch.Stop();
        var passedCount = results.Count(r => r.Passed);
        var failedCount = results.Count(r => !r.Passed && !r.Skipped);
        var skippedCount = results.Count(r => r.Skipped);
        Console.WriteLine();
        Console.WriteLine($"Total: {results.Count}  Passed: {passedCount}  Failed: {failedCount}  Skipped: {skippedCount}  Elapsed: {totalWatch.Elapsed.TotalSeconds:F2} s");

        if (jsonPath is not null)
        {
            try
            {
                var full = Path.GetFullPath(jsonPath);
                Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                var payload = new
                {
                    executedUtc = DateTimeOffset.UtcNow,
                    filter,
                    total = results.Count,
                    passed = passedCount,
                    failed = failedCount,
                    skipped = skippedCount,
                    durationMs = Math.Round(totalWatch.Elapsed.TotalMilliseconds, 2),
                    results = results.Select(r => new { name = r.Name, passed = r.Passed, skipped = r.Skipped, durationMs = r.DurationMs, error = r.Error }).ToList(),
                };
                File.WriteAllText(full, JsonSerializer.Serialize(payload, new JsonSerializerOptions
                {
                    WriteIndented = true,
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
                }), new UTF8Encoding(false));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine("Could not write test report JSON: " + ex.Message);
            }
        }

        return failedCount == 0 ? 0 : 1;
    }

    private static string FirstStackLine(string? stack)
    {
        if (string.IsNullOrWhiteSpace(stack)) return string.Empty;
        var line = stack.Split('\n').FirstOrDefault(l => l.Contains("Compat.Tests", StringComparison.Ordinal)) ?? stack.Split('\n')[0];
        return line.Trim();
    }
}
