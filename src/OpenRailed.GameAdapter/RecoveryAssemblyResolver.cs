using Mono.Cecil;

namespace OpenRailed.GameAdapter;

internal sealed class RecoveryAssemblyResolver(string corePath) : DefaultAssemblyResolver
{
    private AssemblyDefinition? core;

    public override AssemblyDefinition Resolve(AssemblyNameReference name, ReaderParameters parameters)
    {
        if (name.Name is "mscorlib" or "System.Private.CoreLib")
        {
            return core ??= AssemblyDefinition.ReadAssembly(corePath, new ReaderParameters { AssemblyResolver = this, InMemory = true });
        }
        return base.Resolve(name, parameters);
    }

    protected override void Dispose(bool disposing)
    {
        core?.Dispose();
        base.Dispose(disposing);
    }
}
