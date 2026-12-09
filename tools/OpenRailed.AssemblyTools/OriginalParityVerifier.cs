using System.Collections;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Loader;
using System.Text.Json;

internal static class OriginalParityVerifier
{
    public static int Verify(string originalPath, string recoveredPath, string symbolsPath, string dependencyDirectory, string reportPath)
    {
        var failures = new List<string>();
        var checks = 0;
        using var symbols = JsonDocument.Parse(File.ReadAllText(symbolsPath));
        var renamedMethods = symbols.RootElement.EnumerateArray()
            .ToDictionary(symbol => symbol.GetProperty("Token").GetString()!, symbol => symbol.GetProperty("Renamed").GetString()!);
        var originalContext = new GameAssemblyContext(dependencyDirectory);
        var recoveredContext = new GameAssemblyContext(dependencyDirectory);
        try
        {
            var original = originalContext.LoadFromAssemblyPath(Path.GetFullPath(originalPath));
            var recovered = recoveredContext.LoadFromAssemblyPath(Path.GetFullPath(recoveredPath));
            var originalSeed = original.GetType("a.ak", true)!.GetField("dn")!;
            var recoveredSeed = recovered.GetType("a.ak", true)!.GetField(renamedMethods.GetValueOrDefault(originalSeed.MetadataToken.ToString("X8"), "dn"))!;
            SetSeed(originalSeed, 104729);
            SetSeed(recoveredSeed, 104729);
            var tupleNames = new[] { "m.mV`1", "m.mv`2", "m.mW`3", "m.mw`4", "m.mX`5", "m.mx`6", "m.mY`7", "m.my`8" };
            var random = new Random(104729);
            foreach (var name in tupleNames)
            {
                var originalDefinition = original.GetType(name, true)!;
                var recoveredDefinition = recovered.GetType(name, true)!;
                var arity = originalDefinition.GetGenericArguments().Length;
                foreach (var argumentType in new[] { typeof(int), typeof(string) })
                {
                    foreach (var tailArity in arity == 8 ? Enumerable.Range(1, 7) : new[] { 0 })
                    {
                    var originalArguments = Enumerable.Repeat(argumentType, arity).ToArray();
                    var recoveredArguments = (Type[])originalArguments.Clone();
                    if (tailArity > 0)
                    {
                        originalArguments[^1] = original.GetType(tupleNames[tailArity - 1], true)!.MakeGenericType(Enumerable.Repeat(argumentType, tailArity).ToArray());
                        recoveredArguments[^1] = recovered.GetType(tupleNames[tailArity - 1], true)!.MakeGenericType(Enumerable.Repeat(argumentType, tailArity).ToArray());
                    }
                    var originalType = originalDefinition.MakeGenericType(originalArguments);
                    var recoveredType = recoveredDefinition.MakeGenericType(recoveredArguments);
                    for (var sample = 0; sample < 32; sample++)
                    {
                        var values = Enumerable.Range(0, arity).Select(index => argumentType == typeof(int)
                            ? (object?)random.Next(int.MinValue, int.MaxValue)
                            : sample % 4 == 0 ? null : sample % 4 == 1 ? string.Empty : $"rail-{sample}-{index}").ToArray();
                        var recoveredValues = (object?[])values.Clone();
                        if (tailArity > 0)
                        {
                            var tailValues = Enumerable.Repeat(values[^1], tailArity).ToArray();
                            values[^1] = Activator.CreateInstance(originalArguments[^1], tailValues);
                            recoveredValues[^1] = Activator.CreateInstance(recoveredArguments[^1], tailValues);
                        }
                        var first = Activator.CreateInstance(originalType, values)!;
                        var second = Activator.CreateInstance(recoveredType, recoveredValues)!;
                        var firstCopy = Activator.CreateInstance(originalType, values)!;
                        var secondCopy = Activator.CreateInstance(recoveredType, recoveredValues)!;
                        Compare(first.GetHashCode(), second.GetHashCode(), $"{name}/{argumentType.Name}/{sample}/hash");
                        Compare(first.ToString(), second.ToString(), $"{name}/{argumentType.Name}/{sample}/text");
                        Compare(first.Equals(firstCopy), second.Equals(secondCopy), $"{name}/{argumentType.Name}/{sample}/equal");
                        var different = (object?[])values.Clone();
                        var recoveredDifferent = (object?[])recoveredValues.Clone();
                        different[0] = argumentType == typeof(int) ? 101 : "different-value";
                        recoveredDifferent[0] = different[0];
                        Compare(first.Equals(Activator.CreateInstance(originalType, different)),
                            second.Equals(Activator.CreateInstance(recoveredType, recoveredDifferent)), $"{name}/{argumentType.Name}/{sample}/different");
                        Compare(((IStructuralComparable)first).CompareTo(firstCopy, Comparer.DefaultInvariant),
                            ((IStructuralComparable)second).CompareTo(secondCopy, Comparer.DefaultInvariant), $"{name}/{argumentType.Name}/{sample}/compare");
                    }
                    }
                }
            }
            var originalMapType = original.GetType("A.g`1", true)!.MakeGenericType(typeof(string));
            var recoveredMapType = recovered.GetType("A.g`1", true)!.MakeGenericType(typeof(string));
            var originalMap = Activator.CreateInstance(originalMapType)!;
            var recoveredMap = Activator.CreateInstance(recoveredMapType)!;
            var add = originalMapType.GetMethod("A", new[] { typeof(int), typeof(string) })!;
            var lookup = originalMapType.GetMethod("A", new[] { typeof(int), typeof(string).MakeByRefType() })!;
            var recoveredAdd = FindRecoveredMethod(add, recoveredMapType);
            var recoveredLookup = FindRecoveredMethod(lookup, recoveredMapType);
            for (var index = 0; index < 256; index++)
            {
                var key = index * 7919;
                var value = $"cargo-{index}";
                add.Invoke(originalMap, new object?[] { key, value });
                recoveredAdd.Invoke(recoveredMap, new object?[] { key, value });
            }
            for (var index = -64; index < 320; index++)
            {
                object?[] firstArguments = { index * 7919, null };
                object?[] secondArguments = { index * 7919, null };
                Compare(lookup.Invoke(originalMap, firstArguments), recoveredLookup.Invoke(recoveredMap, secondArguments), $"map/{index}/found");
                Compare(firstArguments[1], secondArguments[1], $"map/{index}/value");
            }
        }
        catch (Exception exception)
        {
            failures.Add(exception.ToString());
        }
        finally
        {
            originalContext.Unload();
            recoveredContext.Unload();
        }
        var report = new { Checks = checks, HashSeed = 104729, Passed = failures.Count == 0 && checks > 0, Failures = failures };
        File.WriteAllText(Path.GetFullPath(reportPath), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine($"Parity checks: {checks}; failures: {failures.Count}");
        return report.Passed ? 0 : 1;

        void Compare(object? expected, object? actual, string name)
        {
            checks++;
            if (!Equals(expected, actual))
            {
                failures.Add($"{name}: expected '{expected}', received '{actual}'.");
            }
        }

        MethodInfo FindRecoveredMethod(MethodInfo originalMethod, Type recoveredType)
        {
            var token = originalMethod.MetadataToken.ToString("X8");
            var methodName = renamedMethods.GetValueOrDefault(token, originalMethod.Name);
            return recoveredType.GetMethod(methodName, originalMethod.GetParameters().Select(parameter => parameter.ParameterType).ToArray())
                ?? throw new MissingMethodException(recoveredType.FullName, methodName);
        }
    }

    private delegate ref int SeedReference();

    private static void SetSeed(FieldInfo field, int seed)
    {
        var method = new DynamicMethod("AccessHashSeed", typeof(int).MakeByRefType(), Type.EmptyTypes, true);
        var generator = method.GetILGenerator();
        generator.Emit(OpCodes.Ldsflda, field);
        generator.Emit(OpCodes.Ret);
        var accessor = method.CreateDelegate<SeedReference>();
        accessor() = seed;
    }

    private sealed class GameAssemblyContext(string dependencyDirectory) : AssemblyLoadContext(isCollectible: true)
    {
        protected override Assembly? Load(AssemblyName assemblyName)
        {
            if (assemblyName.Name is "mscorlib" or "netstandard" or "System"
                || assemblyName.Name?.StartsWith("System.", StringComparison.Ordinal) == true)
            {
                return null;
            }
            var libraryPath = Path.Combine(Path.GetFullPath(dependencyDirectory), assemblyName.Name + ".dll");
            if (File.Exists(libraryPath))
            {
                return LoadFromAssemblyPath(libraryPath);
            }
            var executablePath = Path.ChangeExtension(libraryPath, ".exe");
            return File.Exists(executablePath) ? LoadFromAssemblyPath(executablePath) : null;
        }
    }
}
