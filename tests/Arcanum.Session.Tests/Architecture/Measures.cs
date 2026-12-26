using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Arcanum.Session.Tests.Architecture;

/// <summary>One thing a rule counts: the rule, the name it is listed under, how much of it, and the places in the source.</summary>
internal sealed record Measured(string Rule, string Name, int Count, IReadOnlyList<string> Places);

/// <summary>Counts what the rules of docs/architecture/code-structure.md are about, in the game's source or in a small program that has the same class names.</summary>
internal sealed class Measures(SourceModel model)
{
    public const int LongFile = 1000;
    private const string Owner = "Arcanum.Session.GameSessionOwner", App = "Arcanum.TerrainViewer.TerrainViewerApp", Scene = "Arcanum.TerrainViewer.ViewerScene", Kit = "Arcanum.TerrainViewer.HeroKitTables", Core = "Arcanum.Session.SessionCore";
    private static readonly string[] PortRecords = ["Arcanum.World.AreaScriptWorld", "Arcanum.World.AreaAiScene", "Arcanum.World.AreaAiSharedPorts"];

    private readonly INamedTypeSymbol[] _large = [Need(model, Owner), Need(model, App)];
    // The rule mode, the rules of a session and the profile of every domain in them.
    private readonly INamedTypeSymbol[] _rules = [Need(model, "Arcanum.Session.GameRules"),
        .. Need(model, "Arcanum.Session.GameRules").GetMembers().OfType<IPropertySymbol>().Where(rule => !rule.IsStatic && rule.Type.SpecialType == SpecialType.None).Select(rule => rule.Type).OfType<INamedTypeSymbol>()];

    /// <summary>Counts everything, one entry for each rule and name: overloads that share a name count together.</summary>
    public IReadOnlyList<Measured> All() =>
        new[] { Size(), LongFiles(), FieldsWrittenElsewhere(), StateWrites(), SceneWrites(), CoreWrites(), CoreReaches(), OpenCollections(), OptionalPorts(), DefaultedRules(), Holders() }.SelectMany(rule => rule)
            .GroupBy(one => (one.Rule, one.Name)).Select(same => new Measured(same.Key.Rule, same.Key.Name, same.Sum(one => one.Count), same.SelectMany(one => one.Places).ToList())).ToList();

    /// <summary>Counts the lines and the files of the two large classes.</summary>
    public IEnumerable<Measured> Size()
    {
        foreach (var type in new[] { Owner, App })
        {
            var parts = Parts(type);
            yield return new("lines", Short(type), parts.Sum(Lines), []);
            yield return new("files", Short(type), parts.Count, parts.Select(part => part.Key).ToList());
        }
    }

    public IEnumerable<Measured> LongFiles() => model.Files.Where(file => Lines(file) > LongFile).Select(file => new Measured("long-file", file.Key, 1, [$"{file.Key}: {Lines(file)} lines"]));

    /// <summary>Lists the fields of the two classes that a file other than the one declaring them sets, with the number of such files. A name of the app
    /// that sets a member of the running scene (<c>_areaSession</c>) or of the session that sets one of its core (<c>_random</c>) counts like the field it was.</summary>
    public IEnumerable<Measured> FieldsWrittenElsewhere()
    {
        var names = _large.SelectMany(type => type.GetMembers()).Where(member => member is IFieldSymbol || SetsScene(member)).Select(member => member is IFieldSymbol field ? FieldName(field) : member.Name).ToHashSet(StringComparer.Ordinal);
        var writes = Read(file => Written(file).Where(target => names.Contains(NameOf(target))), (target, symbol, file) =>
            symbol is IFieldSymbol or IPropertySymbol && _large.Contains(symbol.ContainingType, SymbolEqualityComparer.Default)
            && symbol.DeclaringSyntaxReferences.All(declared => declared.SyntaxTree.FilePath != file.Path));
        return writes.GroupBy(write => $"{write.Symbol.ContainingType.Name}.{write.Symbol.Name}")
            .Select(group => new Measured("field-written-elsewhere", group.Key, group.Select(write => write.File.Key).Distinct().Count(), group.Select(write => write.File.At(write.Node)).ToList()));
    }

    /// <summary>Counts, for each session state class and each file, the places outside the class that set a member of it or change a collection it holds.</summary>
    public IEnumerable<Measured> StateWrites()
    {
        var names = Types().Where(type => IsState(type.Symbol)).SelectMany(type => type.Symbol.GetMembers()).Select(member => member.Name).ToHashSet(StringComparer.Ordinal);
        return Read(file => Written(file).Concat(Changed(file)).SelectMany(Chain).Where(node => names.Contains(NameOf(node))), (node, symbol, file) =>
                symbol is IFieldSymbol or IPropertySymbol && IsState(symbol.ContainingType) && !Within(node, symbol.ContainingType, file))
            .GroupBy(write => $"{write.Symbol.ContainingType.Name} from {write.File.Key}").Select(group => new Measured("state-write", group.Key, group.Count(), group.Select(write => write.File.At(write.Node)).ToList()));
    }

    // A property written as `{ get => _scene.X; set => _scene.X = value; }`, or the same with `_core`.
    private static bool SetsScene(ISymbol member) => member is IPropertySymbol { SetMethod.DeclaringSyntaxReferences: [var setter, ..] }
        && setter.GetSyntax().DescendantNodes().OfType<AssignmentExpressionSyntax>().Any(set => set.Left is MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.Text: "_scene" or "_core" } });

    /// <summary>Counts, for each file, the places outside the client's app that set the running scene or name a method that does: every other part of the client only reads it.</summary>
    public IEnumerable<Measured> SceneWrites()
    {
        var app = Need(model, App);
        INamedTypeSymbol[] scene = [Need(model, Scene), Need(model, Kit)];
        var names = scene.SelectMany(type => type.GetMembers()).Select(member => member.Name).ToHashSet(StringComparer.Ordinal);
        bool Outside(SyntaxNode node, ISymbol symbol, SourceFile file) => scene.Contains(symbol.ContainingType, SymbolEqualityComparer.Default) && !Within(node, app, file) && !Within(node, symbol.ContainingType, file);
        // A method of the scene that returns nothing (the kit's Take) is there to change it: naming one counts, whether it is called there or kept as a delegate.
        return Read(file => Written(file).Where(target => names.Contains(NameOf(target))), (target, symbol, file) => symbol is IFieldSymbol or IPropertySymbol && Outside(target, symbol, file))
            .Concat(Read(file => file.Nodes<IdentifierNameSyntax>().Where(name => names.Contains(NameOf(name))), (name, symbol, file) => symbol is IMethodSymbol { ReturnsVoid: true, MethodKind: MethodKind.Ordinary } && Outside(name, symbol, file)))
            .GroupBy(write => write.File.Key).Select(group => new Measured("scene-write", group.Key, group.Count(), group.Select(write => write.File.At(write.Node)).ToList()));
    }

    /// <summary>Counts, for each file, the places outside the session's owner that set what the core shares. The random numbers are every part's to set.</summary>
    public IEnumerable<Measured> CoreWrites()
    {
        INamedTypeSymbol owner = Need(model, Owner), core = Need(model, Core);
        var names = core.GetMembers().Select(member => member.Name).Where(name => name != "Random").ToHashSet(StringComparer.Ordinal);
        return Read(file => Written(file).Where(target => names.Contains(NameOf(target))), (target, symbol, file) =>
                symbol is IFieldSymbol or IPropertySymbol && SymbolEqualityComparer.Default.Equals(symbol.ContainingType, core) && !Within(target, owner, file) && !Within(target, core, file))
            .GroupBy(write => write.File.Key).Select(group => new Measured("core-write", group.Key, group.Count(), group.Select(write => write.File.At(write.Node)).ToList()));
    }

    /// <summary>Lists the session state classes and large classes that can be reached from the core, through the types of its members and of what they hold.</summary>
    public IEnumerable<Measured> CoreReaches()
    {
        var seen = new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default) { Need(model, Core) };
        var open = new Queue<ITypeSymbol>(seen);
        while (open.TryDequeue(out var type))
        {
            if (type is INamedTypeSymbol named && (IsState(named) || _large.Contains(named, SymbolEqualityComparer.Default))) yield return new("core-reaches", named.Name, 1, []);
            else foreach (var next in Held(type)) if (seen.Add(next)) open.Enqueue(next);
        }
    }

    // The types a type is made of or hands out: the type around it, base, interfaces, type arguments, elements, and those of all fields, properties, parameters and results. Of a library's type only the arguments.
    private static IEnumerable<ITypeSymbol> Held(ITypeSymbol type)
    {
        var parts = type switch { IArrayTypeSymbol array => [array.ElementType], INamedTypeSymbol named => named.TypeArguments, _ => Enumerable.Empty<ITypeSymbol>() };
        // Dictionary<int, X>.ValueCollection names X only in the type around it.
        if (type.ContainingType is { } around) parts = parts.Append(around);
        if (!type.Locations.Any(place => place.IsInSource)) return parts;
        return parts.Concat(type.AllInterfaces).Concat(type.BaseType is { } under ? [under] : []).Concat(type.GetMembers().SelectMany(member => member switch
        {
            IFieldSymbol field => [field.Type],
            IPropertySymbol property => [property.Type],
            IMethodSymbol method => method.Parameters.Select(given => given.Type).Append(method.ReturnType),
            _ => Enumerable.Empty<ITypeSymbol>(),
        }));
    }

    /// <summary>Lists the members of the session state classes that hand out a collection anyone can change.</summary>
    public IEnumerable<Measured> OpenCollections() =>
        from type in Types() where IsState(type.Symbol)
        from member in type.Symbol.GetMembers()
        where member.DeclaredAccessibility != Accessibility.Private && !member.IsImplicitlyDeclared
        let held = member switch { IFieldSymbol field => field.Type, IPropertySymbol property => property.Type, IMethodSymbol { MethodKind: MethodKind.Ordinary } method when HandsOut(method) => method.ReturnType, _ => null }
        where held is not null && Changeable(held)
        select new Measured("open-collection", $"{type.Symbol.Name}.{member.Name}", 1, [type.File.Key]);

    /// <summary>Lists the ports of the given records that may be left out.</summary>
    public IEnumerable<Measured> OptionalPorts() =>
        from name in PortRecords
        let type = Need(model, name)
        from port in type.GetMembers().OfType<IPropertySymbol>()
        where !port.IsImplicitlyDeclared && !port.IsStatic && port.SetMethod is not null && !port.IsRequired
        where !type.InstanceConstructors.Any(made => made.Parameters.Any(given => given.Name == port.Name && !given.IsOptional))
        select new Measured("optional-port", $"{type.Name}.{port.Name}", 1, []);

    /// <summary>Lists the parameters and settable members of a rules type that take a default when nobody passes them.</summary>
    public IEnumerable<Measured> DefaultedRules()
    {
        foreach (var file in model.Files)
        {
            SemanticModel? meaning = null;
            foreach (var given in file.Nodes<ParameterSyntax>().Where(given => given.Default is not null && given.Type is not null))
                if ((meaning ??= model.Meaning(file)).GetDeclaredSymbol(given) is { } symbol && IsRulesType(symbol.Type))
                    yield return new("defaulted-rules", $"{symbol.ContainingType.Name}.{symbol.ContainingSymbol.Name}({symbol.Name})", 1, [file.At(given)]);
            foreach (var member in file.Nodes<PropertyDeclarationSyntax>().Where(member => member.AccessorList?.Accessors.Any(accessor => accessor.Keyword.Text is "init" or "set") == true))
                if (!member.Modifiers.Any(SyntaxKind.RequiredKeyword) && !member.Modifiers.Any(SyntaxKind.PrivateKeyword) && (meaning ??= model.Meaning(file)).GetDeclaredSymbol(member) is IPropertySymbol { SetMethod.DeclaredAccessibility: not Accessibility.Private } property && IsRulesType(property.Type))
                    yield return new("defaulted-rules", $"{property.ContainingType.Name}.{property.Name}", 1, [file.At(member)]);
        }
    }

    /// <summary>Lists the classes that are given one of the two large classes or keep it.</summary>
    public IEnumerable<Measured> Holders()
    {
        return from type in Types()
               where !_large.Contains(type.Symbol, SymbolEqualityComparer.Default)
               let held = type.Symbol.GetMembers().SelectMany(member => member switch
               {
                   IFieldSymbol field => [field.Type],
                   IPropertySymbol property => [property.Type],
                   IMethodSymbol { MethodKind: MethodKind.Constructor } made => made.Parameters.Select(given => given.Type),
                   _ => Enumerable.Empty<ITypeSymbol>(),
               })
               from one in _large
               where held.Any(what => Mentions(what, one))
               select new Measured("holds-large-class", $"{type.Symbol.ToDisplayString(SymbolDisplayFormat.CSharpShortErrorMessageFormat)} holds {one.Name}", 1, [type.File.Key]);
    }

    // The eleven state classes of the study and the four beside them, by their names: a new one is one more *Domain.
    private static bool IsState(INamedTypeSymbol type) => type.ContainingAssembly.Name == "Arcanum.Session" && (type.Name.EndsWith("Domain", StringComparison.Ordinal) || type.Name is "Story" or "SessionMapChanges");

    private static INamedTypeSymbol Need(SourceModel source, string name) => source.Type(name) ?? throw new InvalidOperationException($"{name} is not in the source: a rule of docs/architecture/code-structure.md counts it. Change Measures.cs with the class.");

    private static int Lines(SourceFile file) => file.Tree.GetText().ToString().Count(letter => letter == '\n');
    private static string Short(string type) => type[(type.LastIndexOf('.') + 1)..];
    private static string FieldName(IFieldSymbol field) => field.AssociatedSymbol?.Name ?? field.Name;

    private List<SourceFile> Parts(string type) =>
        Need(model, type).DeclaringSyntaxReferences.Select(part => part.SyntaxTree).Distinct().Select(tree => model.Files.Single(file => file.Tree == tree)).ToList();

    private IEnumerable<(INamedTypeSymbol Symbol, SourceFile File)> Types()
    {
        var seen = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
        foreach (var file in model.Files)
            foreach (var node in file.Nodes<TypeDeclarationSyntax>())
                if (model.Meaning(file).GetDeclaredSymbol(node) is { } symbol && seen.Add(symbol)) yield return (symbol, file);
    }

    private IEnumerable<(ExpressionSyntax Node, ISymbol Symbol, SourceFile File)> Read(Func<SourceFile, IEnumerable<ExpressionSyntax>> find, Func<ExpressionSyntax, ISymbol, SourceFile, bool> counts) =>
        model.Files.AsParallel().AsOrdered().SelectMany(file =>
        {
            var meaning = model.Meaning(file);
            return find(file).Select(node => (node, symbol: meaning.GetSymbolInfo(node) is var info ? info.Symbol ?? info.CandidateSymbols.FirstOrDefault() : null))
                .Where(found => found.symbol is not null && counts(found.node, found.symbol, file)).Select(found => (found.node, found.symbol!, file)).ToList();
        }).ToList();

    // What an assignment, a step up or down, or a ref or out argument sets.
    private static IEnumerable<ExpressionSyntax> Written(SourceFile file) => file.Tree.GetRoot().DescendantNodes().SelectMany(node => node switch
    {
        AssignmentExpressionSyntax set => Targets(set.Left),
        PrefixUnaryExpressionSyntax step when step.IsKind(SyntaxKind.PreIncrementExpression) || step.IsKind(SyntaxKind.PreDecrementExpression) => [step.Operand],
        PostfixUnaryExpressionSyntax step when step.IsKind(SyntaxKind.PostIncrementExpression) || step.IsKind(SyntaxKind.PostDecrementExpression) => [step.Operand],
        ArgumentSyntax given when given.RefKindKeyword.IsKind(SyntaxKind.RefKeyword) || given.RefKindKeyword.IsKind(SyntaxKind.OutKeyword) => [given.Expression],
        _ => Enumerable.Empty<ExpressionSyntax>(),
    }).Select(Bare);

    // The parts of a tuple, also of one inside another, or the one thing that is set.
    private static IEnumerable<ExpressionSyntax> Targets(ExpressionSyntax left) => Bare(left) is TupleExpressionSyntax tuple ? tuple.Arguments.SelectMany(part => Targets(part.Expression)) : [left];

    // The collection a call such as Add or Remove changes.
    private static IEnumerable<ExpressionSyntax> Changed(SourceFile file) => file.Nodes<InvocationExpressionSyntax>()
        .Where(call => NameOf(call.Expression) is var name && (Changes.Contains(name) || PartChanges.Contains(name))).Select(call => Before(call.Expression)).OfType<ExpressionSyntax>();

    private static readonly HashSet<string> Changes = ["Add", "AddRange", "AddFirst", "AddLast", "TryAdd", "Insert", "InsertRange", "Remove", "RemoveAll", "RemoveAt", "RemoveRange", "RemoveWhere", "RemoveFirst",
        "RemoveLast", "Clear", "Enqueue", "Dequeue", "TryDequeue", "Push", "Pop", "TryPop", "UnionWith", "ExceptWith", "IntersectWith", "SymmetricExceptWith", "Sort", "Reverse", "SetValue", "EnsureCapacity"];

    // The methods that change a part a state class holds (HeroLists, HolderLists, TakenItems, ObjectRecords and Seed of the inventory): only that class calls them. A new one gets its name here.
    private static readonly HashSet<string> PartChanges = ["AddKit", "InsertKit", "AddPc", "AddMade", "AddPlaced", "ReplacePlaced", "ReplaceMade", "SetGiven", "TakeGiven", "NoteLastDrop", "ForgetLastDrop", "RestoreLastDrop",
        "Replace", "AddPile", "ReplacePile", "RemovePile", "LeaveItem", "AddPool", "RemovePool", "AddCreated", "MoveCreated", "RemoveCreated", "ReleaseRun", "NumberGiven", "AddCreatedHolder", "RemoveCreatedHolder", "KeepRows"];

    // The expression and everything it was reached through: _party.Records[x] gives itself, _party.Records and _party.
    private static IEnumerable<ExpressionSyntax> Chain(ExpressionSyntax node)
    {
        for (ExpressionSyntax? at = Bare(node); at is not null;)
        {
            if (at is not (ElementAccessExpressionSyntax or ElementBindingExpressionSyntax)) yield return at;
            at = Before(at);
        }
    }

    // What stands before the last dot or index, also before a question mark: _party.Records of _party.Records?.Add.
    private static ExpressionSyntax? Before(ExpressionSyntax node) => node switch
    {
        MemberAccessExpressionSyntax member => Bare(member.Expression),
        ElementAccessExpressionSyntax element => Bare(element.Expression),
        MemberBindingExpressionSyntax or ElementBindingExpressionSyntax => Bare(node.Ancestors().OfType<ConditionalAccessExpressionSyntax>().First(maybe => maybe.WhenNotNull.Span.Contains(node.Span)).Expression),
        _ => null,
    };

    private static ExpressionSyntax Bare(ExpressionSyntax node) => node switch
    {
        ParenthesizedExpressionSyntax inner => Bare(inner.Expression),
        PostfixUnaryExpressionSyntax sure when sure.IsKind(SyntaxKind.SuppressNullableWarningExpression) => Bare(sure.Operand),
        _ => node,
    };

    private static string NameOf(ExpressionSyntax node) => node switch { IdentifierNameSyntax name => name.Identifier.Text, MemberAccessExpressionSyntax member => member.Name.Identifier.Text, MemberBindingExpressionSyntax member => member.Name.Identifier.Text, _ => "" };

    private bool Within(SyntaxNode node, INamedTypeSymbol type, SourceFile file) =>
        node.Ancestors().OfType<TypeDeclarationSyntax>().Any(around => SymbolEqualityComparer.Default.Equals(model.Meaning(file).GetDeclaredSymbol(around), type));

    // A method that returns one of the class's own fields or properties, or a part of one; a list it makes for the caller is the caller's.
    private bool HandsOut(IMethodSymbol method) => Changeable(method.ReturnType) && method.DeclaringSyntaxReferences.Select(part => part.GetSyntax()).Any(node =>
        node.DescendantNodes().Where(part => part is ReturnStatementSyntax or ArrowExpressionClauseSyntax).SelectMany(part => part.DescendantNodes().OfType<ExpressionSyntax>().Take(1))
            .SelectMany(Results).SelectMany(Chain).Any(part => method.ContainingType.GetMembers(NameOf(part)).Any(member => member is IFieldSymbol or IPropertySymbol)));

    private static IEnumerable<ExpressionSyntax> Results(ExpressionSyntax node) => Bare(node) switch
    {
        SwitchExpressionSyntax choice => choice.Arms.SelectMany(arm => Results(arm.Expression)),
        ConditionalExpressionSyntax choice => Results(choice.WhenTrue).Concat(Results(choice.WhenFalse)),
        BinaryExpressionSyntax either when either.IsKind(SyntaxKind.CoalesceExpression) => Results(either.Left).Concat(Results(either.Right)),
        var one => [one],
    };

    private static bool Changeable(ITypeSymbol type) => type is IArrayTypeSymbol || type.BaseType is { } under && Changeable(under) || type.Name is "List" or "Dictionary" or "HashSet" or "SortedSet" or "SortedDictionary" or "SortedList" or "Queue" or "Stack" or "LinkedList"
        or "IList" or "IDictionary" or "ISet" or "ICollection" or "PriorityQueue";

    private bool IsRulesType(ITypeSymbol type) => (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } maybe ? maybe.TypeArguments[0] : type) is INamedTypeSymbol named && _rules.Contains(named, SymbolEqualityComparer.Default);

    private static bool Mentions(ITypeSymbol what, INamedTypeSymbol type) => SymbolEqualityComparer.Default.Equals(what, type)
        || what is INamedTypeSymbol named && named.TypeArguments.Any(part => Mentions(part, type)) || what is IArrayTypeSymbol array && Mentions(array.ElementType, type);
}
