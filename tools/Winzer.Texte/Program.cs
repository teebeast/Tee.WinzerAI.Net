// Zieht alle Textvorlagen aus dem Quellcode und vergleicht sie mit der englischen Übersetzung.
//   dotnet run --project tools/Winzer.Texte -- <Wurzel des Repositorys> [Ausgabedatei]
// Gemeldet werden Vorlagen ohne Übersetzung. Platzhalter stehen als {0}, {1}, … in der Reihenfolge des Quelltexts.
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

Console.OutputEncoding = Encoding.UTF8;
var root = args.Length > 0 ? args[0] : ".";
var known = new HashSet<string>();
var table = Path.Combine(root, "src", "Winzer.Presentation", "Texte", "en.txt");
if (File.Exists(table))
{
    foreach (var line in File.ReadAllLines(table))
    {
        // Mit ! beginnen Kennungen, die keine Übersetzung brauchen
        if (line.StartsWith('!')) known.Add(line[1..]);
        var tab = line.IndexOf('\t');
        if (tab > 0 && line[0] != '#') known.Add(line[..tab]);
    }
}

// Lesbares Format der Tabelle: Zeilenumbruch und Tabulator als Escape
static string Escape(string s) => s.Replace("\\", "\\\\").Replace("\n", "\\n").Replace("\t", "\\t");

var found = new Dictionary<string, string>();
foreach (var project in new[] { "Winzer.Engine", "Winzer.Presentation", "Winzer.Ui" })
{
    foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "src", project), "*.cs", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
    {
        var parts = file.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (parts.Contains("obj") || parts.Contains("bin") || parts[^1] is "ThirdPartyNotices.cs" or "AutoPilot.cs" or "AppHost.cs" or "Translator.cs") continue;
        var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(file), new CSharpParseOptions(LanguageVersion.Preview));
        foreach (var node in tree.GetRoot().DescendantNodes())
        {
            if (!IsText(node) || node.Parent is BinaryExpressionSyntax up && up.IsKind(SyntaxKind.AddExpression) && Concat(up)) continue;
            if (IsInternal(node)) continue;
            var builder = new StringBuilder();
            var holes = 0;
            Append((ExpressionSyntax)node, builder, ref holes);
            var text = builder.ToString();
            var literal = System.Text.RegularExpressions.Regex.Replace(text, @"\{\d+\}", "");
            if (!literal.Any(char.IsLetter) || LooksTechnical(literal)) continue;
            found.TryAdd(Escape(text), $"{parts[^1]}:{node.GetLocation().GetLineSpan().StartLinePosition.Line + 1}");
        }
    }
}

var missing = found.Where(f => !known.Contains(f.Key)).ToList();
var output = missing.Select(m => $"{m.Value}\t{m.Key}");
if (args.Length > 1) File.WriteAllLines(args[1], output);
else foreach (var line in output) Console.WriteLine(line);
Console.Error.WriteLine($"{found.Count} Vorlagen, {missing.Count} ohne Übersetzung");
return missing.Count == 0 ? 0 : 1;

static bool IsText(SyntaxNode node) =>
    node is LiteralExpressionSyntax { RawKind: (int)SyntaxKind.StringLiteralExpression } or InterpolatedStringExpressionSyntax
    || node is BinaryExpressionSyntax b && b.IsKind(SyntaxKind.AddExpression) && Concat(b);

// Verkettung, in der mindestens ein Teil ein Text ist
static bool Concat(BinaryExpressionSyntax b) =>
    Plain(b.Left) is var l && Plain(b.Right) is var r && (IsText(l) || IsText(r));

static ExpressionSyntax Plain(ExpressionSyntax e) => e is ParenthesizedExpressionSyntax p ? Plain(p.Expression) : e;

static void Append(ExpressionSyntax e, StringBuilder to, ref int holes)
{
    switch (Plain(e))
    {
        case LiteralExpressionSyntax { RawKind: (int)SyntaxKind.StringLiteralExpression } literal:
            to.Append(literal.Token.ValueText);
            break;
        case InterpolatedStringExpressionSyntax text:
            foreach (var part in text.Contents)
            {
                if (part is InterpolatedStringTextSyntax t) to.Append(t.TextToken.ValueText.Replace("{{", "{").Replace("}}", "}"));
                else to.Append('{').Append(holes++).Append('}');
            }
            break;
        case BinaryExpressionSyntax b when b.IsKind(SyntaxKind.AddExpression) && Concat(b):
            Append(b.Left, to, ref holes);
            Append(b.Right, to, ref holes);
            break;
        default:
            to.Append('{').Append(holes++).Append('}');
            break;
    }
}

// Schlüssel, Kennungen und Pfade, die nie auf dem Bildschirm stehen
static bool IsInternal(SyntaxNode node)
{
    for (var n = node.Parent; n is not null and not StatementSyntax and not MemberDeclarationSyntax; n = n.Parent)
    {
        if (n is AttributeSyntax or CaseSwitchLabelSyntax or ConstantPatternSyntax or BracketedArgumentListSyntax) return true;
        if (n is ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax call })
        {
            var name = call.Expression is MemberAccessExpressionSyntax m ? m.Name.Identifier.Text : call.Expression.ToString();
            if (name is "Contains" or "StartsWith" or "EndsWith" or "Replace" or "Split" or "Selected"
                or "Fill" or "Stroke" or "Path" or "Parse" or "GetSetting" or "SetSetting" or "GetEnvironmentVariable" or "NewId" or "VerticalGradient" or "HorizontalGradient"
                or "ParseSvgPathData" or "Reveal" or "Since" or "Restart" or "FromFamilyName" or "ToString" or "ThrowIfNull"
                || name is "Select" or "SetPage" && node.Parent == n) return true;
        }
        if (n is ThrowExpressionSyntax) return true;
        if (n is LambdaExpressionSyntax) return false;
    }
    for (var n = node.Parent; n is not null; n = n.Parent)
    {
        if (n is AttributeSyntax or ThrowStatementSyntax or CaseSwitchLabelSyntax) return true;
    }
    return false;
}

static bool LooksTechnical(string s) =>
    s.StartsWith('#') || System.Text.RegularExpressions.Regex.IsMatch(s, @"^[Mm] ?-?[\d. ]|^[a-z][a-zA-Z0-9]*[-._:][\w.\-:]*$|^[MLCQZzqlcvhaAHV0-9 .,\-]+$|^[#,0.]+$|^WINZER_");
