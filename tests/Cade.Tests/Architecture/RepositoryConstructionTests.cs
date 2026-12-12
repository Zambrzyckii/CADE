using System.Reflection;
using System.Reflection.Emit;
using Cade.Adapters.Local.WorkspaceGit;
using LibGit2Sharp;

namespace Cade.Tests.Architecture;

public sealed class RepositoryConstructionTests
{
    private const BindingFlags AllDeclared =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    private static readonly string[] Allowed =
    [
        "Cade.Adapters.Local.Workspaces.WorkspaceCloner",
        "Cade.Adapters.Local.Workspaces.RepositoryMirror",
        "Cade.Adapters.Local.WorkspaceGit.VerifiedWorkspaceRepository",
        "Cade.Adapters.Local.WorkspaceGit.BranchPusher",
        "Cade.Adapters.Local.Harness.GitHarness",
        "Cade.Adapters.Local.Harness.GitConfigCommitAuthor",
    ];

    private static readonly Dictionary<short, OpCode> OpCodeTable = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(field => field.FieldType == typeof(OpCode))
        .Select(field => (OpCode)field.GetValue(null)!)
        .ToDictionary(code => code.Value);

    private static readonly Lazy<SortedSet<string>> Constructing = new(FindConstructingTypes);

    [Fact]
    public void Only_the_allowed_types_construct_a_repository()
    {
        var others = Constructing.Value.Except(Allowed).ToList();

        Assert.True(
            others.Count == 0,
            $"Only {string.Join(", ", Allowed)} may construct a LibGit2Sharp.Repository. Also constructing one: [{string.Join(", ", others)}].");
    }

    [Fact]
    public void The_scan_finds_the_verified_opener()
    {
        Assert.Contains(typeof(VerifiedWorkspaceRepository).FullName!, Constructing.Value);
    }

    private static SortedSet<string> FindConstructingTypes()
    {
        var assembly = typeof(VerifiedWorkspaceRepository).Assembly;
        var found = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var type in assembly.GetTypes())
        {
            var members = type.GetMethods(AllDeclared).Cast<MethodBase>().Concat(type.GetConstructors(AllDeclared));
            foreach (var member in members)
            {
                var il = member.GetMethodBody()?.GetILAsByteArray();
                if (il is not null && ConstructsRepository(type, member, il))
                {
                    found.Add(Outermost(type).FullName!);
                }
            }
        }

        return found;
    }

    private static bool ConstructsRepository(Type type, MethodBase member, byte[] il)
    {
        var typeArguments = type.IsGenericType ? type.GetGenericArguments() : null;
        var methodArguments = member.IsGenericMethod ? member.GetGenericArguments() : null;
        var position = 0;
        while (position < il.Length)
        {
            var code = il[position++] == 0xFE
                ? OpCodeTable[(short)(0xFE00 | il[position++])]
                : OpCodeTable[il[position - 1]];
            if (code.OperandType == OperandType.InlineMethod)
            {
                var token = BitConverter.ToInt32(il, position);
                var target = type.Module.ResolveMethod(token, typeArguments, methodArguments);
                if (target is ConstructorInfo { DeclaringType: { } declaring } && declaring == typeof(Repository))
                {
                    return true;
                }
            }

            position += OperandSize(code, il, position);
        }

        return false;
    }

    private static int OperandSize(OpCode code, byte[] il, int position) => code.OperandType switch
    {
        OperandType.InlineNone => 0,
        OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
        OperandType.InlineVar => 2,
        OperandType.InlineI8 or OperandType.InlineR => 8,
        OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(il, position),
        _ => 4,
    };

    private static Type Outermost(Type type)
    {
        while (type.DeclaringType is { } outer)
        {
            type = outer;
        }

        return type;
    }
}
