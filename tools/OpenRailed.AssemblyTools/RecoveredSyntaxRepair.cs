using ICSharpCode.Decompiler.CSharp;
using ICSharpCode.Decompiler.CSharp.Syntax;
using ICSharpCode.Decompiler.TypeSystem;

internal static class RecoveredSyntaxRepair
{
    public static int Repair(SyntaxTree tree, CSharpDecompiler lambdaDecompiler, HashSet<string> fixedBufferFields)
    {
        var repairs = 0;
        foreach (var interpolation in tree.Descendants.OfType<Interpolation>())
        {
            interpolation.Expression = new ParenthesizedExpression(interpolation.Expression.Clone());
        }
        var typeBuilder = new TypeSystemAstBuilder { AlwaysUseGlobal = true, UseAliases = false, AlwaysUseShortTypeNames = false };
        foreach (var expression in tree.Descendants.OfType<TypeReferenceExpression>().ToArray())
        {
            var type = expression.Type.GetResolveResult().Type;
            if (type.Kind != TypeKind.Unknown)
            {
                expression.Type = typeBuilder.ConvertType(type);
            }
        }
        foreach (var declaration in tree.Descendants.OfType<VariableDeclarationStatement>().ToArray())
        {
            if (declaration.Type is not ComposedType { HasRefSpecifier: true } referenceType)
            {
                continue;
            }
            foreach (var variable in declaration.Variables.Where(variable => variable.Initializer.IsNull))
            {
                var unsafeType = typeBuilder.ConvertType(new FullTypeName("System.Runtime.CompilerServices.Unsafe"));
                var target = new MemberReferenceExpression(new TypeReferenceExpression(unsafeType), "NullRef", referenceType.BaseType.Clone());
                variable.Initializer = new DirectionExpression(FieldDirection.Ref, new InvocationExpression(target));
                repairs++;
            }
        }
        foreach (var block in tree.Descendants.OfType<BlockStatement>().ToArray())
        {
            var statements = block.Statements.ToArray();
            var labels = statements.OfType<LabelStatement>().ToDictionary(label => label.Label, label => Array.IndexOf(statements, label));
            var skipped = new HashSet<VariableDeclarationStatement>();
            for (var index = 0; index < statements.Length; index++)
            {
                foreach (var jump in statements[index].DescendantsAndSelf.OfType<GotoStatement>())
                {
                    if (!labels.TryGetValue(jump.Label, out var end) || end <= index)
                    {
                        continue;
                    }
                    foreach (var declaration in statements.Skip(index + 1).Take(end - index - 1).OfType<VariableDeclarationStatement>())
                    {
                        if (declaration.Type is not ComposedType { HasRefSpecifier: true } && declaration.Type.ToString() != "var")
                        {
                            skipped.Add(declaration);
                        }
                    }
                }
            }
            foreach (var declaration in skipped)
            {
                foreach (var variable in declaration.Variables)
                {
                    var hoisted = new VariableDeclarationStatement(declaration.Type.Clone(), variable.Name, new DefaultValueExpression(declaration.Type.Clone()));
                    block.Statements.InsertBefore(block.Statements.First(), hoisted);
                    if (!variable.Initializer.IsNull)
                    {
                        block.InsertChildBefore(declaration, new ExpressionStatement(new AssignmentExpression(
                            new IdentifierExpression(variable.Name), variable.Initializer.Clone())), BlockStatement.StatementRole);
                    }
                }
                declaration.Remove();
                repairs++;
            }
        }
        foreach (var attribute in tree.Descendants.OfType<ICSharpCode.Decompiler.CSharp.Syntax.Attribute>().ToArray())
        {
            if (attribute.Type.GetResolveResult().Type.FullName != "System.Runtime.CompilerServices.ExtensionAttribute")
            {
                continue;
            }
            if (attribute.Parent?.Parent is MethodDeclaration method && method.Parameters.Count > 0)
            {
                method.Parameters.First().HasThisModifier = true;
            }
            var section = attribute.Parent;
            attribute.Remove();
            if (section is AttributeSection empty && empty.Attributes.Count == 0)
            {
                section.Remove();
            }
            repairs++;
        }
        foreach (var constructor in tree.Descendants.OfType<ConstructorDeclaration>().ToArray())
        {
            var calls = constructor.Body.Descendants.OfType<InvocationExpression>()
                .Where(invocation => invocation.Target is MemberReferenceExpression { MemberName: ".ctor" }).ToArray();
            if (calls.Length == 0)
            {
                continue;
            }
            if (constructor.GetSymbol() is IMethod method)
            {
                var recoveredTree = lambdaDecompiler.Decompile(new[] { method.MetadataToken });
                var recovered = recoveredTree.Descendants.OfType<ConstructorDeclaration>().FirstOrDefault();
                if (recovered is not null && !recovered.Body.Descendants.OfType<MemberReferenceExpression>()
                    .Any(reference => reference.MemberName == ".ctor"))
                {
                    constructor.ReplaceWith(recovered.Clone());
                    repairs++;
                    continue;
                }
            }
            foreach (var call in calls)
            {
                if (call.Target is MemberReferenceExpression { Target: BaseReferenceExpression } && call.Arguments.Count == 0
                    && call.Parent is ExpressionStatement statement)
                {
                    statement.Remove();
                    repairs++;
                }
            }
        }
        foreach (var address in tree.Descendants.OfType<UnaryOperatorExpression>()
            .Where(expression => expression.Operator == UnaryOperatorType.AddressOf).ToArray())
        {
            if (address.Expression is not MemberReferenceExpression firstElement
                || !address.Ancestors.OfType<FixedStatement>().Any())
            {
                continue;
            }
            var fieldName = firstElement.Target switch
            {
                IdentifierExpression identifier => identifier.Identifier,
                MemberReferenceExpression member => member.MemberName,
                _ => string.Empty
            };
            if (fixedBufferFields.Contains(fieldName))
            {
                address.ReplaceWith(firstElement.Target.Clone());
                repairs++;
            }
        }
        return repairs;
    }
}
