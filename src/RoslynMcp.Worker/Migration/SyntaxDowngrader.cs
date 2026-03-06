using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace RoslynMcp.Worker.Migration;

/// <summary>
/// Понижает версию синтаксиса C# кода. Трансформирует конструкции из новых версий
/// C# в эквивалентный код, компилируемый в старой версии.
/// Основной сценарий: C# 13 (net9.0) -> C# 8 (netcoreapp3.1).
/// </summary>
public sealed class SyntaxDowngrader : CSharpSyntaxRewriter
{
    private readonly LanguageVersion _targetVersion;
    private readonly List<string> _appliedTransforms = new();

    public IReadOnlyList<string> AppliedTransforms => _appliedTransforms;

    public SyntaxDowngrader(LanguageVersion targetVersion)
    {
        _targetVersion = targetVersion;
    }

    /// <summary>Применить все трансформации к дереву синтаксиса.</summary>
    public SyntaxNode Downgrade(SyntaxNode root)
    {
        return Visit(root);
    }

    /// <summary>Применить к исходному коду (строка).</summary>
    public static (string code, List<string> transforms) DowngradeCode(
        string sourceCode, LanguageVersion targetVersion)
    {
        var tree = CSharpSyntaxTree.ParseText(sourceCode,
            new CSharpParseOptions(LanguageVersion.Latest));
        var root = tree.GetRoot();

        var downgrader = new SyntaxDowngrader(targetVersion);
        var newRoot = downgrader.Downgrade(root);

        return (newRoot.NormalizeWhitespace().ToFullString(), downgrader._appliedTransforms);
    }

    // ========== C# 10: File-scoped namespace -> Block namespace ==========
    public override SyntaxNode? VisitFileScopedNamespaceDeclaration(
        FileScopedNamespaceDeclarationSyntax node)
    {
        if (_targetVersion < LanguageVersion.CSharp10)
        {
            _appliedTransforms.Add("File-scoped namespace -> block namespace");

            // Собрать все using'и ДО namespace
            var compilationUnit = node.Parent as CompilationUnitSyntax;
            var externs = compilationUnit?.Externs ?? default;
            var usingsBeforeNs = compilationUnit?.Usings ?? default;

            var blockNamespace = SyntaxFactory.NamespaceDeclaration(node.Name)
                .WithUsings(node.Usings)
                .WithMembers(node.Members)
                .WithLeadingTrivia(node.GetLeadingTrivia())
                .WithTrailingTrivia(node.GetTrailingTrivia());

            return base.VisitNamespaceDeclaration(blockNamespace);
        }

        return base.VisitFileScopedNamespaceDeclaration(node);
    }

    // ========== C# 9: Record -> Class ==========
    public override SyntaxNode? VisitRecordDeclaration(RecordDeclarationSyntax node)
    {
        if (_targetVersion < LanguageVersion.CSharp9)
        {
            _appliedTransforms.Add($"Record '{node.Identifier.Text}' -> class");

            // Собрать свойства из positional parameters
            var members = new List<MemberDeclarationSyntax>();

            if (node.ParameterList != null)
            {
                foreach (var param in node.ParameterList.Parameters)
                {
                    // Создать property с get; set;
                    var property = SyntaxFactory.PropertyDeclaration(
                            param.Type!, param.Identifier)
                        .WithModifiers(SyntaxFactory.TokenList(
                            SyntaxFactory.Token(SyntaxKind.PublicKeyword)))
                        .WithAccessorList(SyntaxFactory.AccessorList(
                            SyntaxFactory.List(new[]
                            {
                                SyntaxFactory.AccessorDeclaration(SyntaxKind.GetAccessorDeclaration)
                                    .WithSemicolonToken(SyntaxFactory.Token(SyntaxKind.SemicolonToken)),
                                SyntaxFactory.AccessorDeclaration(SyntaxKind.SetAccessorDeclaration)
                                    .WithSemicolonToken(SyntaxFactory.Token(SyntaxKind.SemicolonToken))
                            })));
                    members.Add(property);
                }

                // Создать конструктор
                var ctorParams = node.ParameterList.Parameters.Select(p =>
                    SyntaxFactory.Parameter(
                        SyntaxFactory.Identifier(ToCamelCase(p.Identifier.Text)))
                        .WithType(p.Type!)).ToArray();

                var ctorBody = node.ParameterList.Parameters.Select(p =>
                    SyntaxFactory.ExpressionStatement(
                        SyntaxFactory.AssignmentExpression(
                            SyntaxKind.SimpleAssignmentExpression,
                            SyntaxFactory.IdentifierName(p.Identifier.Text),
                            SyntaxFactory.IdentifierName(ToCamelCase(p.Identifier.Text)))
                    )).ToArray();

                var ctor = SyntaxFactory.ConstructorDeclaration(node.Identifier)
                    .WithModifiers(SyntaxFactory.TokenList(
                        SyntaxFactory.Token(SyntaxKind.PublicKeyword)))
                    .WithParameterList(SyntaxFactory.ParameterList(
                        SyntaxFactory.SeparatedList(ctorParams)))
                    .WithBody(SyntaxFactory.Block(ctorBody));

                members.Add(ctor);
            }

            // Добавить существующие members
            members.AddRange(node.Members.Select(m => (MemberDeclarationSyntax)Visit(m)!));

            var classDecl = SyntaxFactory.ClassDeclaration(node.Identifier)
                .WithModifiers(node.Modifiers)
                .WithBaseList(node.BaseList)
                .WithMembers(SyntaxFactory.List(members))
                .WithLeadingTrivia(node.GetLeadingTrivia());

            return classDecl;
        }

        return base.VisitRecordDeclaration(node);
    }

    // ========== C# 9: Init accessor -> Set accessor ==========
    public override SyntaxNode? VisitAccessorDeclaration(AccessorDeclarationSyntax node)
    {
        if (_targetVersion < LanguageVersion.CSharp9 &&
            node.Keyword.IsKind(SyntaxKind.InitKeyword))
        {
            _appliedTransforms.Add("Init accessor -> set");

            return SyntaxFactory.AccessorDeclaration(SyntaxKind.SetAccessorDeclaration)
                .WithModifiers(node.Modifiers)
                .WithBody(node.Body)
                .WithSemicolonToken(node.SemicolonToken)
                .WithLeadingTrivia(node.GetLeadingTrivia())
                .WithTrailingTrivia(node.GetTrailingTrivia());
        }

        return base.VisitAccessorDeclaration(node);
    }

    // ========== C# 9: Pattern matching (is not null) -> != null ==========
    public override SyntaxNode? VisitIsPatternExpression(IsPatternExpressionSyntax node)
    {
        if (_targetVersion < LanguageVersion.CSharp9)
        {
            // `x is not null` -> `x != null`
            if (node.Pattern is UnaryPatternSyntax { OperatorToken.RawKind: (int)SyntaxKind.NotKeyword } unary)
            {
                if (unary.Pattern is ConstantPatternSyntax { Expression: LiteralExpressionSyntax literal }
                    && literal.IsKind(SyntaxKind.NullLiteralExpression))
                {
                    _appliedTransforms.Add("is not null -> != null");
                    return SyntaxFactory.BinaryExpression(
                        SyntaxKind.NotEqualsExpression,
                        (ExpressionSyntax)Visit(node.Expression)!,
                        SyntaxFactory.LiteralExpression(SyntaxKind.NullLiteralExpression));
                }
            }

            // `x is null` -> `x == null`
            if (node.Pattern is ConstantPatternSyntax { Expression: LiteralExpressionSyntax nullLiteral }
                && nullLiteral.IsKind(SyntaxKind.NullLiteralExpression))
            {
                _appliedTransforms.Add("is null -> == null");
                return SyntaxFactory.BinaryExpression(
                    SyntaxKind.EqualsExpression,
                    (ExpressionSyntax)Visit(node.Expression)!,
                    SyntaxFactory.LiteralExpression(SyntaxKind.NullLiteralExpression));
            }
        }

        return base.VisitIsPatternExpression(node);
    }

    // ========== C# 9: Target-typed new -> explicit new ==========
    // `List<int> x = new()` -> `List<int> x = new List<int>()`
    // Это сложная трансформация, требующая SemanticModel -- помечаем как TODO
    public override SyntaxNode? VisitImplicitObjectCreationExpression(
        ImplicitObjectCreationExpressionSyntax node)
    {
        if (_targetVersion < LanguageVersion.CSharp9)
        {
            _appliedTransforms.Add("Target-typed new() -- requires manual fix (need type name)");
            // Без SemanticModel невозможно определить тип -- оставляем как есть,
            // добавляем комментарий
            return node.WithLeadingTrivia(
                SyntaxFactory.Comment("/* TODO: replace new() with explicit type */ "),
                SyntaxFactory.Space);
        }

        return base.VisitImplicitObjectCreationExpression(node);
    }

    // ========== C# 10: Global using -> обычный using ==========
    // Global usings -- на уровне CompilationUnit, собираем для добавления в каждый файл
    public override SyntaxNode? VisitUsingDirective(UsingDirectiveSyntax node)
    {
        if (_targetVersion < LanguageVersion.CSharp10 && node.GlobalKeyword != default)
        {
            _appliedTransforms.Add($"Global using {node.Name} -> regular using");
            // Убрать keyword "global"
            return node
                .WithGlobalKeyword(default)
                .WithLeadingTrivia(node.GetLeadingTrivia());
        }

        return base.VisitUsingDirective(node);
    }

    // ========== C# 11: Raw string literals -> verbatim strings ==========
    public override SyntaxNode? VisitLiteralExpression(LiteralExpressionSyntax node)
    {
        if (_targetVersion < LanguageVersion.CSharp11 &&
            node.Token.IsKind(SyntaxKind.MultiLineRawStringLiteralToken))
        {
            _appliedTransforms.Add("Raw string literal -> verbatim string");
            var text = node.Token.ValueText;
            var escaped = text.Replace("\"", "\"\"");
            return SyntaxFactory.LiteralExpression(
                SyntaxKind.StringLiteralExpression,
                SyntaxFactory.Literal($"@\"{escaped}\"", text));
        }

        return base.VisitLiteralExpression(node);
    }

    // ========== C# 12: Primary constructor -> explicit constructor ==========
    public override SyntaxNode? VisitClassDeclaration(ClassDeclarationSyntax node)
    {
        if (_targetVersion < LanguageVersion.CSharp12 && node.ParameterList != null)
        {
            _appliedTransforms.Add($"Primary constructor on '{node.Identifier.Text}' -> explicit constructor");

            var fields = new List<MemberDeclarationSyntax>();
            var assignments = new List<StatementSyntax>();

            foreach (var param in node.ParameterList.Parameters)
            {
                var fieldName = $"_{ToCamelCase(param.Identifier.Text)}";

                // private readonly field
                fields.Add(SyntaxFactory.FieldDeclaration(
                    SyntaxFactory.VariableDeclaration(param.Type!)
                        .WithVariables(SyntaxFactory.SingletonSeparatedList(
                            SyntaxFactory.VariableDeclarator(fieldName))))
                    .WithModifiers(SyntaxFactory.TokenList(
                        SyntaxFactory.Token(SyntaxKind.PrivateKeyword),
                        SyntaxFactory.Token(SyntaxKind.ReadOnlyKeyword))));

                // assignment in ctor
                assignments.Add(SyntaxFactory.ExpressionStatement(
                    SyntaxFactory.AssignmentExpression(
                        SyntaxKind.SimpleAssignmentExpression,
                        SyntaxFactory.IdentifierName(fieldName),
                        SyntaxFactory.IdentifierName(param.Identifier))));
            }

            // Constructor
            var ctor = SyntaxFactory.ConstructorDeclaration(node.Identifier)
                .WithModifiers(SyntaxFactory.TokenList(
                    SyntaxFactory.Token(SyntaxKind.PublicKeyword)))
                .WithParameterList(node.ParameterList)
                .WithBody(SyntaxFactory.Block(assignments));

            var newMembers = SyntaxFactory.List(
                fields
                    .Concat(new[] { (MemberDeclarationSyntax)ctor })
                    .Concat(node.Members));

            var newClass = node
                .WithParameterList(null)
                .WithMembers(newMembers);

            return base.VisitClassDeclaration(newClass);
        }

        return base.VisitClassDeclaration(node);
    }

    // ========== C# 12: Collection expressions -> explicit ==========
    // [1, 2, 3] -> new List<int> { 1, 2, 3 } -- требует SemanticModel, помечаем TODO
    public override SyntaxNode? VisitCollectionExpression(CollectionExpressionSyntax node)
    {
        if (_targetVersion < LanguageVersion.CSharp12)
        {
            _appliedTransforms.Add("Collection expression [..] -- requires manual fix");
            return node.WithLeadingTrivia(
                SyntaxFactory.Comment("/* TODO: replace collection expression with explicit type */ "));
        }

        return base.VisitCollectionExpression(node);
    }

    // ========== Утилиты ==========
    private static string ToCamelCase(string name)
    {
        if (string.IsNullOrEmpty(name)) return name;
        return char.ToLowerInvariant(name[0]) + name[1..];
    }
}
