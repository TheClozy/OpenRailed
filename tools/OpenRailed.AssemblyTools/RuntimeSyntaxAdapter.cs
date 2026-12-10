using ICSharpCode.Decompiler.CSharp.Syntax;
using ICSharpCode.Decompiler.TypeSystem;

internal static class RuntimeSyntaxAdapter
{
    public static int Adapt(SyntaxTree tree)
    {
        var repairs = 0;
        var compatibility = new TypeSystemAstBuilder { AlwaysUseGlobal = true, AlwaysUseShortTypeNames = false, UseAliases = false };
        AstType Helper(string name) => compatibility.ConvertType(new FullTypeName("OpenRailed.Runtime.Compatibility." + name));
        foreach (var field in tree.Descendants.OfType<ObjectCreateExpression>().Where(creation => creation.Type.ToString() is "pC" or "global::p.pC"
            && creation.Ancestors.OfType<TypeDeclaration>().FirstOrDefault()?.Name == "Oi").ToArray())
        {
            field.Type = Helper("NativeSessionField");
            repairs++;
        }
        foreach (var method in tree.Descendants.OfType<MethodDeclaration>().Where(method => method.Parent is TypeDeclaration { Name: "pa" }
            && method.Name == "a" && method.Parameters.Count == 2))
        {
            var block = method.Body.Statements.OfType<IfElseStatement>().FirstOrDefault()?.TrueStatement as BlockStatement;
            if (block is null) continue;
            var playerParam = method.Parameters.ElementAt(1).Name;
            block.Statements.Add(new ExpressionStatement(new InvocationExpression(
                new MemberReferenceExpression(new TypeReferenceExpression(Helper("NativeSeedInput")), "Begin"),
                new ThisReferenceExpression(),
                new IdentifierExpression(playerParam),
                new MemberReferenceExpression(new BaseReferenceExpression(), "Property_aV_448CF9B1"))));
            repairs++;
        }
        foreach (var method in tree.Descendants.OfType<MethodDeclaration>().Where(method => method.Parent is TypeDeclaration { Name: "pa" }
            && method.Name == "A" && method.Parameters.Count == 1 && method.Parameters.Single().Type.ToString() == "Io"))
        {
            var baseCall = method.Body.Statements.OfType<ExpressionStatement>().FirstOrDefault(statement =>
                statement.Expression is InvocationExpression { Target: MemberReferenceExpression { Target: BaseReferenceExpression, MemberName: "A" } });
            if (baseCall is null) continue;
            var contextParam = method.Parameters.Single().Name;
            var updateCall = new ExpressionStatement(new InvocationExpression(
                new MemberReferenceExpression(new TypeReferenceExpression(Helper("NativeSeedInput")), "Update"),
                new ThisReferenceExpression(),
                new MemberReferenceExpression(new BaseReferenceExpression(), "Property_aV_448CF9B1"),
                new LambdaExpression
                {
                    Parameters = { new ParameterDeclaration { Name = "value" } },
                    Body = new InvocationExpression(new MemberReferenceExpression(new BaseReferenceExpression(), "A"), new IdentifierExpression(contextParam), new IdentifierExpression("value"))
                },
                new LambdaExpression
                {
                    Body = new InvocationExpression(new MemberReferenceExpression(new BaseReferenceExpression(), "G"), new IdentifierExpression(contextParam))
                },
                new LambdaExpression
                {
                    Parameters = { new ParameterDeclaration { Name = "cancel" } },
                    Body = new InvocationExpression(new MemberReferenceExpression(new BaseReferenceExpression(), "a"), new IdentifierExpression(contextParam), new IdentifierExpression("cancel"))
                }));
            var syncCall = new ExpressionStatement(new InvocationExpression(
                new MemberReferenceExpression(new TypeReferenceExpression(Helper("NativeSeedInput")), "Sync"),
                new ThisReferenceExpression(),
                new MemberReferenceExpression(new BaseReferenceExpression(), "Property_aV_448CF9B1")));
            method.Body.Statements.InsertBefore(baseCall, updateCall);
            method.Body.Statements.InsertAfter(baseCall, syncCall);
            repairs += 2;
        }
        foreach (var method in tree.Descendants.OfType<MethodDeclaration>().Where(method => method.Parent is TypeDeclaration { Name: "pa" }
            && method.Name == "aT" && method.Parameters.Count == 0))
        {
            method.Body.Statements.InsertBefore(method.Body.Statements.First(), new ExpressionStatement(new InvocationExpression(
                new MemberReferenceExpression(new TypeReferenceExpression(Helper("NativeSeedInput")), "Stop"),
                new ThisReferenceExpression())));
            repairs++;
        }
        foreach (var method in tree.Descendants.OfType<MethodDeclaration>().Where(method => method.Parent is TypeDeclaration { Name: "JR" }
            && method.Name == "a" && method.Parameters.Count == 1 && method.Parameters.Single().Type.ToString() == "ulong"))
        {
            var laVariables = new HashSet<string>(
                method.Descendants.OfType<VariableDeclarationStatement>()
                    .Where(declaration => declaration.Type.ToString().Contains("La<int>", StringComparison.Ordinal))
                    .SelectMany(declaration => declaration.Variables.Select(variable => variable.Name)),
                StringComparer.Ordinal);
            if (laVariables.Count == 0) continue;
            foreach (var invocation in method.Descendants.OfType<InvocationExpression>())
            {
                if (invocation.Arguments.Count == 2
                    && invocation.Target is MemberReferenceExpression { MemberName: "A", Target: IdentifierExpression receiver } member
                    && laVariables.Contains(receiver.Identifier))
                {
                    member.MemberName = "B";
                    repairs++;
                }
            }
        }
        foreach (var promotion in tree.Descendants.OfType<IfElseStatement>().Where(statement => statement.Ancestors.OfType<MethodDeclaration>().FirstOrDefault() is { Name: "ac", Parent: TypeDeclaration { Name: "OI" } }
            && statement.Descendants.OfType<ObjectCreateExpression>().Any(creation => creation.Type.ToString() is "Pf" or "global::P.Pf" && creation.Descendants.OfType<MemberReferenceExpression>().Any(reference => reference.MemberName == "Brw"))).ToArray())
        {
            promotion.Remove();
            repairs++;
        }
        foreach (var statement in tree.Descendants.OfType<ExpressionStatement>().Where(statement => statement.Ancestors.OfType<TypeDeclaration>().FirstOrDefault()?.Name == "OK"
            && statement.Expression is InvocationExpression { Target: MemberReferenceExpression { MemberName: "A" } }
            && statement.Descendants.OfType<ObjectCreateExpression>().Any(creation => creation.Type.ToString() is "Pf" or "global::P.Pf")
            && statement.Descendants.OfType<MemberReferenceExpression>().Any(reference => reference.MemberName == "Graphics")).ToArray())
        {
            statement.Remove();
            repairs++;
        }
        foreach (var statement in tree.Descendants.OfType<ExpressionStatement>().Where(statement => statement.Ancestors.OfType<TypeDeclaration>().FirstOrDefault()?.Name == "Ha"
            && statement.Expression is InvocationExpression { Target: MemberReferenceExpression { MemberName: "Add" } }
            && statement.Descendants.OfType<PrimitiveExpression>().Any(value => value.Value is string name && name == "graphics")).ToArray())
        {
            statement.Remove();
            repairs++;
        }
        foreach (var method in tree.Descendants.OfType<MethodDeclaration>().Where(method => method.Parent is TypeDeclaration { Name: "LX" } && method.Name == "Method_060039CC"))
        {
            var handled = new InvocationExpression(new MemberReferenceExpression(new TypeReferenceExpression(Helper("NativeLanMenu")), "HandleHostLoss"));
            method.Body.Statements.InsertBefore(method.Body.Statements.First(), new IfElseStatement(handled, new BlockStatement { Statements = { new ReturnStatement() } }));
            repairs++;
        }
        foreach (var method in tree.Descendants.OfType<MethodDeclaration>().Where(method => method.Parent is TypeDeclaration { Name: "OJ" } && method.Name == "A" && method.Parameters.Count == 1 && method.Parameters.Single().Type.ToString() == "Io"))
        {
            var guard = new BlockStatement();
            guard.Statements.Add(new ExpressionStatement(new InvocationExpression(new MemberReferenceExpression(new BaseReferenceExpression(), "A"), new IdentifierExpression(method.Parameters.Single().Name))));
            guard.Statements.Add(new ReturnStatement());
            method.Body.Statements.InsertBefore(method.Body.Statements.First(), new IfElseStatement(new IsExpression(new ThisReferenceExpression(), Helper("NativeLanMenu")), guard));
            repairs++;
        }
        foreach (var menu in tree.Descendants.OfType<MethodDeclaration>().Where(method => method.Name == "ac" && method.Parent is TypeDeclaration { Name: "OO" }))
        {
            var call = menu.Descendants.OfType<ExpressionStatement>().First(statement => statement.Expression.ToString().Contains("lu.A(cAN)", StringComparison.Ordinal) || statement.Expression.ToString().Contains("lu.A (cAN)", StringComparison.Ordinal));
            var button = new InvocationExpression(new MemberReferenceExpression(new TypeReferenceExpression(Helper("NativeLanMenu")), "ModeButton"), new ThisReferenceExpression());
            menu.Body.Statements.InsertAfter(call, new ExpressionStatement(new InvocationExpression(new MemberReferenceExpression(new IdentifierExpression("lu"), "A"), button)));
            repairs++;
        }
        foreach (var method in tree.Descendants.OfType<MethodDeclaration>().Where(method => method.Parent is TypeDeclaration { Name: "OO" } && method.Name is "Method_060037C6" or "Method_060037C2"))
        {
            method.Body.Statements.InsertBefore(method.Body.Statements.First(), new ExpressionStatement(new InvocationExpression(new MemberReferenceExpression(new TypeReferenceExpression(Helper("NativeLanMenu")), "UseLocal"))));
            repairs++;
        }
        foreach (var menu in tree.Descendants.OfType<MethodDeclaration>().Where(method => method.Name == "ac" && method.Parent is TypeDeclaration { Name: "OJ" }))
        {
            var call = menu.Descendants.OfType<ExpressionStatement>().First(statement => statement.Expression.ToString().Contains("Type_02000482.JoinPrivate", StringComparison.Ordinal));
            var button = new InvocationExpression(new MemberReferenceExpression(new TypeReferenceExpression(Helper("NativeLanMenu")), "ModeButton"), new ThisReferenceExpression());
            menu.Body.Statements.InsertAfter(call, new ExpressionStatement(new InvocationExpression(new MemberReferenceExpression(new IdentifierExpression("lu"), "A"), button)));
            repairs++;
        }
        foreach (var creation in tree.Descendants.OfType<ObjectCreateExpression>().Where(creation => creation.Type.ToString() is "OJ" or "global::O.OJ").ToArray())
        {
            creation.ReplaceWith(new InvocationExpression(new MemberReferenceExpression(new TypeReferenceExpression(Helper("NativeLanMenu")), "OnlineOrLan")));
            repairs++;
        }
        foreach (var creation in tree.Descendants.OfType<ObjectCreateExpression>().Where(creation => creation.Type.ToString() is "Oi" or "global::O.Oi").ToArray())
        {
            if (creation.Ancestors.OfType<MethodDeclaration>().FirstOrDefault() is not { Name: "Method_0600363C" }) continue;
            creation.ReplaceWith(new InvocationExpression(new MemberReferenceExpression(new TypeReferenceExpression(Helper("NativeLanMenu")), "JoinOrLan"), creation.Arguments.First().Clone()));
            repairs++;
        }
        foreach (var method in tree.Descendants.OfType<MethodDeclaration>().Where(item => item.Name == "aE" && item.Parent is TypeDeclaration { Name: "Nj" }))
        {
            method.Body = new BlockStatement { Statements = { new ReturnStatement(new PrimitiveExpression(false)) } };
            repairs++;
        }
        foreach (var branch in tree.Descendants.OfType<IfElseStatement>().ToArray())
        {
            if (branch.TrueStatement is BlockStatement block && block.Statements.OfType<VariableDeclarationStatement>().Any(item => item.ToString().Contains(".DiscordButton", StringComparison.Ordinal)))
            {
                branch.ReplaceWith(branch.FalseStatement.IsNull ? new BlockStatement() : branch.FalseStatement.Clone());
                repairs++;
            }
        }
        var functions = new HashSet<string>(StringComparer.Ordinal)
        {
            "SDL_AddEventWatch", "SDL_SetWindowPosition", "SDL_GetPlatform", "SDL_GetKeyFromScancode",
            "SDL_JoystickNameForIndex", "SDL_GameControllerGetType"
        };
        var builder = new TypeSystemAstBuilder { AlwaysUseGlobal = true, AlwaysUseShortTypeNames = false, UseAliases = false };
        foreach (var reference in tree.Descendants.OfType<MemberReferenceExpression>().ToArray())
        {
            if (reference.MemberName == "OpenStream" && reference.Target.ToString() is "TitleContainer" or "Microsoft.Xna.Framework.TitleContainer" or "global::Microsoft.Xna.Framework.TitleContainer")
            {
                reference.Target = new TypeReferenceExpression(builder.ConvertType(new FullTypeName("OpenRailed.Runtime.Compatibility.PortableContent")));
                repairs++;
                continue;
            }
            if (!functions.Contains(reference.MemberName))
            {
                continue;
            }
            var target = reference.Target.ToString();
            if (target is "SDL" or "SDL2.SDL" or "global::SDL2.SDL")
            {
                reference.Target = new TypeReferenceExpression(builder.ConvertType(new FullTypeName("OpenRailed.Runtime.Compatibility.LegacySdl")));
                repairs++;
            }
        }
        foreach (var literal in tree.Descendants.OfType<PrimitiveExpression>().ToArray())
        {
            if (literal.Value is string path && path.StartsWith("Content\\", StringComparison.Ordinal))
            {
                literal.ReplaceWith(new PrimitiveExpression(path.Replace('\\', '/')));
                repairs++;
            }
        }
        foreach (var method in tree.Descendants.OfType<MethodDeclaration>().Where(method => method.Name == "m" && method.Parent is TypeDeclaration { Name: "gr" }))
        {
            foreach (var statement in method.Body.Statements.OfType<ExpressionStatement>().ToArray())
            {
                if (statement.Expression is InvocationExpression { Target: MemberReferenceExpression { Target: IdentifierExpression receiver } } invocation
                    && receiver.Identifier is "aOJ" or "aOI" or "aOG" or "ani" or "anj")
                {
                    statement.ReplaceWith(new IfElseStatement(new BinaryOperatorExpression(receiver.Clone(), BinaryOperatorType.InEquality, new NullReferenceExpression()),
                        new BlockStatement { Statements = { new ExpressionStatement(invocation.Clone()) } }));
                    repairs++;
                }
            }
        }
        return repairs;
    }
}
