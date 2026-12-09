using System.Text.Json;
using System.Security.Cryptography;
using ICSharpCode.Decompiler;
using ICSharpCode.Decompiler.CSharp;
using ICSharpCode.Decompiler.CSharp.Syntax;
using ICSharpCode.Decompiler.Metadata;
using Mono.Cecil;

namespace OpenRailed.GameAdapter;

internal static class SourceRecovery
{
    public static string Recover(string inputPath, string outputDirectory, IReadOnlyCollection<string> referenceDirectories, Action<string> progress, CancellationToken cancellationToken)
    {
        var inputHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(inputPath)));
        Directory.CreateDirectory(outputDirectory);
        using var resolver = new RecoveryAssemblyResolver(Path.Combine(referenceDirectories.First(), "mscorlib.dll"));
        foreach (var directory in referenceDirectories) resolver.AddSearchDirectory(directory);
        resolver.AddSearchDirectory(Path.GetDirectoryName(inputPath)!);
        progress("Recovering game assembly");
        using var module = ReadInputModule(inputPath, outputDirectory, new ReaderParameters
        {
            AssemblyResolver = resolver,
            ReadSymbols = false,
            InMemory = true
        });
        var types = module.GetTypes().ToArray();
        var methods = types.SelectMany(type => type.Methods).ToArray();
        foreach (var method in methods.Where(method => method.HasBody))
        {
            _ = method.Body.Instructions.Count;
        }
        var originalNames = types.Cast<MemberReference>().Concat(types.SelectMany(type => type.Fields)).Concat(methods)
            .ToDictionary(member => member, member => member.FullName);
        var memberReferences = module.GetMemberReferences().Concat(methods.Where(method => method.HasBody)
            .SelectMany(method => method.Body.Instructions).Select(instruction => instruction.Operand).OfType<MemberReference>())
            .Select(reference => reference is MethodSpecification specification ? specification.ElementMethod : reference).Distinct()
            .Select(reference => (Reference: reference, Definition: ResolveMember(reference)))
            .Where(pair => pair.Definition is not null && pair.Definition.DeclaringType.Module == module)
            .ToArray();
        var typeReferences = module.GetTypeReferences()
            .Select(reference => (Reference: reference, Definition: ResolveType(reference)))
            .Where(pair => pair.Definition?.Module == module)
            .ToArray();
        progress("Normalizing game API");
        var restoredPropertyCount = RestoreProperties(types);
        foreach (var method in methods)
        {
            foreach (var attribute in method.CustomAttributes.Where(attribute => attribute.AttributeType.FullName is
                "System.Runtime.CompilerServices.IteratorStateMachineAttribute" or
                "System.Runtime.CompilerServices.AsyncStateMachineAttribute").ToArray())
            {
                method.CustomAttributes.Remove(attribute);
            }
        }
        foreach (var field in types.SelectMany(type => type.Fields).Where(field => field.IsPublic))
        {
            var fieldType = ResolveType(field.FieldType);
            if (fieldType?.Module == module && fieldType.IsNested)
            {
                fieldType.IsNestedPublic = true;
            }
        }
        foreach (var type in types.Where(type => type.Name != "<Module>"))
        {
            foreach (var attribute in type.CustomAttributes.Where(attribute => attribute.AttributeType.FullName ==
                "System.Diagnostics.DebuggerTypeProxyAttribute").ToArray())
            {
                type.CustomAttributes.Remove(attribute);
            }
            if (type.IsNested)
            {
                type.IsNestedPublic = true;
            }
            else
            {
                type.IsPublic = true;
            }
        }
        var mappings = new List<object>();
        var nativeImports = methods.Where(method => method.IsPInvokeImpl)
            .GroupBy(method => method.PInvokeInfo.Module.Name)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => new
            {
                Library = group.Key,
                EntryPoints = group.Select(method => method.PInvokeInfo.EntryPoint).Distinct().Order().ToArray()
            }).ToArray();
        var originalMethodCount = methods.Length;
        var originalFieldCount = types.Sum(type => type.Fields.Count);

        foreach (var type in types)
        {
            foreach (var parameter in type.GenericParameters)
            {
                parameter.Name = $"TypeArgument{parameter.Position}";
            }

            if (type.IsNested && IsObfuscated(type.Name.Split('`')[0]))
            {
                var arity = type.HasGenericParameters ? $"`{type.GenericParameters.Count}" : string.Empty;
                Rename(type, $"Type_{type.MetadataToken.ToUInt32():X8}{arity}");
            }

            foreach (var field in type.Fields.Where(field => IsObfuscated(field.Name)))
            {
                Rename(field, $"Field_{field.MetadataToken.ToUInt32():X8}");
            }

            foreach (var method in type.Methods)
            {
                foreach (var parameter in method.GenericParameters)
                {
                    parameter.Name = $"MethodArgument{parameter.Position}";
                }

                if (!method.IsConstructor && !method.IsVirtual && !method.IsSpecialName
                    && (method.Name == type.Name.Split('`')[0]
                        || (method.IsPrivate && !method.HasOverrides && IsObfuscated(method.Name))
                        || (method.Parameters.Any(parameter => parameter.IsOptional) && IsObfuscated(method.Name))
                        || (type.HasGenericParameters && method.IsStatic && IsObfuscated(method.Name))))
                {
                    Rename(method, $"Method_{method.MetadataToken.ToUInt32():X8}");
                }
            }
        }

        foreach (var property in types.SelectMany(type => type.Properties))
        {
            for (var index = 0; index < property.Parameters.Count; index++)
            {
                var parameterName = $"index{index}";
                property.Parameters[index].Name = parameterName;
                if (property.GetMethod is { } propertyGetter)
                {
                    propertyGetter.Parameters[index].Name = parameterName;
                }
                if (property.SetMethod is { } propertySetter)
                {
                    propertySetter.Parameters[index].Name = parameterName;
                }
            }
            if (property.GetMethod is { } getter && !getter.HasOverrides)
            {
                Rename(getter, "get_" + property.Name);
            }
            if (property.SetMethod is { } setter)
            {
                setter.Parameters.Last().Name = "value";
                if (!setter.HasOverrides)
                {
                    Rename(setter, "set_" + property.Name);
                }
            }
        }

        foreach (var pair in typeReferences)
        {
            pair.Reference.Name = pair.Definition!.Name;
        }

        foreach (var pair in memberReferences)
        {
            pair.Reference.Name = pair.Definition!.Name;
        }

        var normalizedPath = Path.Combine(outputDirectory, "Unrailed.Normalized.dll");
        module.Write(normalizedPath);
        VerifyNormalizedModule(module, normalizedPath, resolver);
        File.WriteAllText(Path.Combine(outputDirectory, "symbols.json"), JsonSerializer.Serialize(mappings, new JsonSerializerOptions { WriteIndented = true }));
        File.WriteAllText(Path.Combine(outputDirectory, "native-imports.json"), JsonSerializer.Serialize(nativeImports, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine($"Normalized {mappings.Count} symbols across {types.Length} types.");

        var settings = new DecompilerSettings
        {
            ThrowOnAssemblyResolveErrors = false,
            YieldReturn = false,
            AnonymousMethods = false,
            AsyncAwait = false,
            OptionalArguments = false,
            ExtensionMethods = false,
            UseRefLocalsForAccurateOrderOfEvaluation = false,
            SeparateLocalVariableDeclarations = false,
            AlwaysUseGlobal = true
        };
        var assemblyResolver = new UniversalAssemblyResolver(normalizedPath, false, ".NETFramework,Version=v4.5.2");
        assemblyResolver.AddSearchDirectory(Path.GetDirectoryName(inputPath)!);
        foreach (var directory in referenceDirectories) assemblyResolver.AddSearchDirectory(directory);
        progress("Adapting game code");
        cancellationToken.ThrowIfCancellationRequested();
        var decompiler = new CSharpDecompiler(normalizedPath, assemblyResolver, settings) { CancellationToken = cancellationToken };
        var tree = decompiler.DecompileWholeModuleAsSingleFile();
        var lambdaSettings = settings.Clone();
        lambdaSettings.AnonymousMethods = true;
        var lambdaDecompiler = new CSharpDecompiler(normalizedPath, assemblyResolver, lambdaSettings) { CancellationToken = cancellationToken };
        var syntaxRepairCount = RecoveredSyntaxRepair.Repair(tree, lambdaDecompiler,
            types.SelectMany(type => type.Fields).Where(field => field.CustomAttributes.Any(attribute =>
                attribute.AttributeType.FullName == "System.Runtime.CompilerServices.FixedBufferAttribute"))
                .Select(field => field.Name).ToHashSet(StringComparer.Ordinal));
        foreach (var comment in tree.Descendants.OfType<Comment>().ToArray())
        {
            comment.Remove();
        }
        foreach (var attributes in tree.Descendants.OfType<AttributeSection>()
            .Where(section => section.AttributeTarget is "assembly" or "module").ToArray())
        {
            attributes.Remove();
        }
        var runtimeTree = tree;
        var platformRepairCount = RuntimeSyntaxAdapter.Adapt(runtimeTree);
        var runtimeSource = System.Text.RegularExpressions.Regex.Replace(runtimeTree.ToString(),
            @"(?m)^(\s*)ref (?=[^;\r\n]+ = ref (?:global::)?System\.Runtime\.CompilerServices\.Unsafe\.NullRef<)", "$1scoped ref ");
        File.WriteAllText(Path.Combine(outputDirectory, "OpenRailed.Runtime.cs"), runtimeSource);

        cancellationToken.ThrowIfCancellationRequested();
        if (inputHash != Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(inputPath)))) throw new IOException("The game file changed during adaptation.");
        return Path.Combine(outputDirectory, "OpenRailed.Runtime.cs");

        void Rename(MemberReference member, string name)
        {
            mappings.Add(new { Token = member.MetadataToken.ToUInt32().ToString("X8"), Original = originalNames[member], Renamed = name });
            member.Name = name;
        }


    }

    static bool IsObfuscated(string name) => name.Length <= 2 && name.All(char.IsLetter);

    static IMemberDefinition? ResolveMember(MemberReference reference)
    {
        try
        {
            return reference switch
            {
                MethodReference method => method.Resolve(),
                FieldReference field => field.Resolve(),
                _ => null
            };
        }
        catch (AssemblyResolutionException)
        {
            return null;
        }
    }

    static TypeDefinition? ResolveType(TypeReference? reference)
    {
        if (reference is null)
        {
            return null;
        }
        try
        {
            return reference.Resolve();
        }
        catch (AssemblyResolutionException)
        {
            return null;
        }
    }

    static ModuleDefinition ReadInputModule(string path, string output, ReaderParameters parameters)
    {
        var container = ModuleDefinition.ReadModule(path, parameters);
        if (container.GetTypes().Count() != 4)
        {
            return container;
        }

        var payload = container.GetTypes().SelectMany(type => type.Methods)
            .Where(method => method.HasBody).SelectMany(method => method.Body.Instructions)
            .Select(instruction => instruction.Operand).OfType<string>()
            .FirstOrDefault(value => value.Length > 1000000);
        if (payload is null)
        {
            return container;
        }

        var data = Convert.FromBase64String(payload);
        Transform(data, 13338, false);
        Transform(data, 13339, true);
        Transform(data, 13337, false);
        if (data[0] != 'M' || data[1] != 'Z')
        {
            container.Dispose();
            throw new InvalidDataException("The embedded assembly format is not supported.");
        }

        var unpackedPath = Path.Combine(output, "Unrailed.Unpacked.dll");
        File.WriteAllBytes(unpackedPath, data);
        container.Dispose();
        Console.WriteLine($"Recovered embedded assembly: {unpackedPath}");
        return ModuleDefinition.ReadModule(unpackedPath, parameters);
    }

    static void Transform(byte[] data, uint seed, bool subtract)
    {
        const ulong multiplier = 6364136223846793005;
        unchecked
        {
            var state = (1UL + seed) * multiplier + 1;
            for (var index = 0; index < data.Length; index++)
            {
                state = state * multiplier + 1;
                var value = (uint)(((state >> 18) ^ state) >> 27);
                var rotation = (int)(state >> 59);
                var key = (byte)((value >> rotation) | (value << -rotation));
                data[index] = subtract ? (byte)(data[index] - key) : (byte)(data[index] ^ key);
            }
        }
    }

    static int RestoreProperties(TypeDefinition[] types)
    {
        var count = 0;
        foreach (var type in types)
        {
            foreach (var property in type.Properties.ToArray())
            {
                if (property.SetMethod is { } setter && IsObfuscated(setter.Name))
                {
                    property.SetMethod = null;
                    setter.SemanticsAttributes &= ~MethodSemanticsAttributes.Setter;
                    if (property.GetMethod is null)
                    {
                        type.Properties.Remove(property);
                    }
                }
            }
            foreach (var method in type.Methods.Where(method => !method.IsGetter && !method.IsSetter))
            {
                var accessor = method.Overrides.FirstOrDefault(reference => reference.Name.StartsWith("get_", StringComparison.Ordinal)
                    || reference.Name.StartsWith("set_", StringComparison.Ordinal)) ?? method;
                var isGetter = accessor.Name.StartsWith("get_", StringComparison.Ordinal);
                var isSetter = accessor.Name.StartsWith("set_", StringComparison.Ordinal);
                var obfuscatedGetter = !isGetter && !isSetter && method.IsSpecialName && IsObfuscated(method.Name)
                    && method.ReturnType.FullName != "System.Void" && !method.IsConstructor;
                var obfuscatedSetter = !isGetter && !isSetter && method.IsSpecialName && IsObfuscated(method.Name)
                    && method.ReturnType.FullName == "System.Void" && method.Parameters.Count > 0 && !method.IsConstructor;
                isGetter |= obfuscatedGetter;
                isSetter |= obfuscatedSetter;
                if (!isGetter && !isSetter)
                {
                    continue;
                }
                var name = obfuscatedGetter || obfuscatedSetter ? PropertyName(method) : accessor.Name[4..];
                if (method.HasOverrides && !obfuscatedGetter && !obfuscatedSetter)
                {
                    var prefix = accessor.DeclaringType.FullName + ".";
                    name = prefix + name;
                    method.Name = prefix + accessor.Name;
                }
                var propertyType = isGetter ? method.ReturnType : method.Parameters.Last().ParameterType;
                var property = type.Properties.FirstOrDefault(property => property.Name == name
                    && property.PropertyType.FullName == propertyType.FullName
                    && (isGetter ? property.GetMethod is null : property.SetMethod is null));
                if (obfuscatedSetter && method.Parameters.Count > 1)
                {
                    property ??= type.Properties.FirstOrDefault(candidate => candidate.SetMethod is null
                        && candidate.PropertyType.FullName == propertyType.FullName
                        && candidate.Parameters.Select(parameter => parameter.ParameterType.FullName)
                            .SequenceEqual(method.Parameters.Take(method.Parameters.Count - 1).Select(parameter => parameter.ParameterType.FullName)));
                }
                if (property is null)
                {
                    property = new PropertyDefinition(name, PropertyAttributes.None, propertyType);
                    foreach (var parameter in method.Parameters.Take(method.Parameters.Count - (isSetter ? 1 : 0)))
                    {
                        property.Parameters.Add(new ParameterDefinition(parameter.Name, parameter.Attributes, parameter.ParameterType));
                    }
                    type.Properties.Add(property);
                    count++;
                }
                if (isGetter)
                {
                    property.GetMethod = method;
                    method.SemanticsAttributes |= MethodSemanticsAttributes.Getter;
                }
                else
                {
                    property.SetMethod = method;
                    method.SemanticsAttributes |= MethodSemanticsAttributes.Setter;
                }
            }
            foreach (var property in type.Properties.Where(property => property.GetMethod is not null
                && IsObfuscated(property.GetMethod.Name)))
            {
                property.Name = PropertyName(property.GetMethod);
            }
            foreach (var property in type.Properties.Where(property => property.HasParameters))
            {
                property.Name = "Item";
            }
        }
        foreach (var type in types)
        {
            foreach (var property in type.Properties)
            {
                foreach (var method in new[] { property.GetMethod, property.SetMethod }.OfType<MethodDefinition>())
                {
                    var target = method.Overrides.FirstOrDefault();
                    if (target is null)
                    {
                        continue;
                    }
                    var definition = target.Resolve();
                    var interfaceProperty = definition.DeclaringType.Properties.FirstOrDefault(candidate => candidate.GetMethod == definition
                        || candidate.SetMethod == definition);
                    if (interfaceProperty is null)
                    {
                        continue;
                    }
                    var prefix = target.DeclaringType.FullName + ".";
                    property.Name = prefix + interfaceProperty.Name;
                    method.Name = prefix + (method.IsGetter ? "get_" : "set_") + interfaceProperty.Name;
                }
            }
        }
        foreach (var type in types.OrderBy(InheritanceDepth))
        {
            foreach (var property in type.Properties)
            {
                var method = property.GetMethod ?? property.SetMethod;
                if (method is null || !method.IsVirtual || method.IsNewSlot)
                {
                    continue;
                }
                var baseReference = type.BaseType;
                var baseType = ResolveType(baseReference);
                while (baseType is not null)
                {
                    var baseMethod = baseType.Methods.FirstOrDefault(candidate => candidate.Name == method.Name
                        && TypeSignature(candidate.ReturnType, baseReference) == method.ReturnType.FullName
                        && candidate.Parameters.Select(parameter => TypeSignature(parameter.ParameterType, baseReference))
                            .SequenceEqual(method.Parameters.Select(parameter => parameter.ParameterType.FullName)));
                    if (baseMethod is not null)
                    {
                        var baseProperty = baseType.Properties.FirstOrDefault(candidate => candidate.GetMethod == baseMethod
                            || candidate.SetMethod == baseMethod);
                        if (baseProperty is not null)
                        {
                            property.Name = baseProperty.Name;
                        }
                        break;
                    }
                    baseReference = baseType.BaseType;
                    baseType = ResolveType(baseReference);
                }
            }
        }
        return count;
    }

    static string PropertyName(MethodDefinition method)
    {
        var signature = method.ReturnType.FullName + ":" + string.Join(",", method.Parameters.Select(parameter => parameter.ParameterType.FullName));
        var hash = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(signature)))[..8];
        return $"Property_{method.Name}_{hash}";
    }

    static string TypeSignature(TypeReference reference, TypeReference? context)
    {
        if (reference is GenericParameter parameter && parameter.Type == GenericParameterType.Type
            && context is GenericInstanceType generic && parameter.Position < generic.GenericArguments.Count)
        {
            return generic.GenericArguments[parameter.Position].FullName;
        }
        if (reference is GenericInstanceType instance)
        {
            return instance.ElementType.FullName + "<" + string.Join(",", instance.GenericArguments.Select(argument => TypeSignature(argument, context))) + ">";
        }
        if (reference is ByReferenceType byReference)
        {
            return TypeSignature(byReference.ElementType, context) + "&";
        }
        return reference.FullName;
    }

    static int InheritanceDepth(TypeDefinition type)
    {
        var depth = 0;
        var current = ResolveType(type.BaseType);
        while (current is not null)
        {
            depth++;
            current = ResolveType(current.BaseType);
        }
        return depth;
    }

    static void VerifyNormalizedModule(ModuleDefinition expected, string path, Mono.Cecil.IAssemblyResolver resolver)
    {
        using var actual = ModuleDefinition.ReadModule(path, new ReaderParameters { AssemblyResolver = resolver });
        var expectedTypes = expected.GetTypes().ToArray();
        var actualTypes = actual.GetTypes().ToArray();
        if (expectedTypes.Length != actualTypes.Length)
        {
            throw new InvalidDataException("The normalized type count changed during serialization.");
        }
        for (var typeIndex = 0; typeIndex < expectedTypes.Length; typeIndex++)
        {
            var before = expectedTypes[typeIndex];
            var after = actualTypes[typeIndex];
            if (before.FullName != after.FullName || before.Methods.Count != after.Methods.Count
                || before.Fields.Count != after.Fields.Count || before.Properties.Count != after.Properties.Count)
            {
                throw new InvalidDataException($"The normalized metadata does not match for {before.FullName}.");
            }
            for (var methodIndex = 0; methodIndex < before.Methods.Count; methodIndex++)
            {
                var original = before.Methods[methodIndex];
                var written = after.Methods[methodIndex];
                if (original.Name != written.Name || original.HasBody != written.HasBody
                    || (original.HasBody && !original.Body.Instructions.Select(instruction => instruction.OpCode.Code)
                        .SequenceEqual(written.Body.Instructions.Select(instruction => instruction.OpCode.Code))))
                {
                    throw new InvalidDataException($"The normalized instruction sequence changed for {original.FullName}.");
                }
                if (original.IsPInvokeImpl && (original.PInvokeInfo.EntryPoint != written.PInvokeInfo.EntryPoint
                    || original.PInvokeInfo.Module.Name != written.PInvokeInfo.Module.Name))
                {
                    throw new InvalidDataException($"The native import changed for {original.FullName}.");
                }
            }
        }
        var expectedResources = expected.Resources.OfType<EmbeddedResource>().ToArray();
        var actualResources = actual.Resources.OfType<EmbeddedResource>().ToArray();
        if (expectedResources.Length != actualResources.Length
            || expectedResources.Where((resource, index) => resource.Name != actualResources[index].Name
                || !resource.GetResourceData().SequenceEqual(actualResources[index].GetResourceData())).Any())
        {
            throw new InvalidDataException("The embedded resources changed during serialization.");
        }
    }

}
