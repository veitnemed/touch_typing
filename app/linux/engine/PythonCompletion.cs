using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace TouchTypingStudio;

internal sealed record PythonSuggestion(string Name, string Kind);
internal sealed record PythonCompletionMatch(int Start, int End, string Prefix, PythonSuggestion[] Items);

internal sealed partial class PythonCompletion(string library, bool strict = false)
{
    internal string SelectedLibrary { get; } = Library(library);
    private SourceContext context;
    private StrictContext strictContext;
    private string contextSource;
    private int contextLine;

    private const string Name = @"[A-Za-z_]\w*";
    private const string Qualified = Name + @"(?:\." + Name + ")*";

    internal static bool IsLibrary(string value) => value is "python" or "numpy" or "matplotlib";
    internal static string Library(string value) => IsLibrary(value) ? value : "python";

    [GeneratedRegex(@"^(?:import (?<module>" + Qualified + @")(?: as (?<alias>" + Name + @"))?|from (?<from>" +
        Qualified + @") import (?<member>" + Name + @")(?: as (?<alias>" + Name + @"))?)")]
    private static partial Regex Import();

    [GeneratedRegex(@"^(?<names>" + Name + @"(?:\s*,\s*" + Name + @")*)(?:\s*:\s*(?<type>" +
        Qualified + @")(?:\[.*?\])?)?\s*(?:=(?!=)\s*(?<value>.*)|$)")]
    private static partial Regex Assignment();

    [GeneratedRegex(@"^(?<kind>class|(?:async )?def) (?<name>" + Name + @")\s*(?:\(|:)")]
    private static partial Regex Definition();

    [GeneratedRegex(@"^\s*(?<call>" + Qualified + @")\s*\(")]
    private static partial Regex Call();

    [GeneratedRegex(@"(?<receiver>" + Qualified + @")$")]
    private static partial Regex Receiver();

    [GeneratedRegex(@"^(?:.*?,\s*|(?:async )?def\s+" + Name + @"\()(?<name>" + Name + @")\s*:\s*(?<type>" +
        Qualified + @")(?:\[.*?\])?(?=\s*[,)=])")]
    private static partial Regex AnnotatedArgument();

    private static bool Identifier(char character) => character == '_' || char.IsLetterOrDigit(character);

    internal PythonCompletionMatch At(string source, int position)
    {
        if (position == source.Length || !Identifier(source[position]) ||
            !strict && PythonHighlight.For(source, "practice.py").Any(span => span.Start <= position && position < span.End &&
                span.Kind is "comment" or "string" or "number")) return null;

        int rowStart = CodeAssist.LineStart(source, position);
        int start = position;
        while (start > rowStart && Identifier(source[start - 1])) start--;
        if (char.IsDigit(source[start])) return null;
        int end = position + 1;
        while (end < source.Length && Identifier(source[end])) end++;
        string prefix = source[start..position];

        IEnumerable<PythonSuggestion> items;
        if (position == start && (start == rowStart || source[start - 1] != '.')) return null;
        if (strict)
        {
            if (!ReferenceEquals(contextSource, source))
            {
                strictContext = new StrictContext(source);
                contextSource = source;
            }
            items = strictContext.At(start);
        }
        else
        {
            string left = source[rowStart..start];
            // The declarations above this line are immutable. Parse them once
            // instead of rescanning every import and definition at each letter.
            if (!ReferenceEquals(contextSource, source) || contextLine != rowStart)
            {
                context = new SourceContext(source, rowStart, SelectedLibrary);
                contextSource = source;
                contextLine = rowStart;
            }
            if (left.EndsWith('.'))
                items = context.AfterDot(left[..^1]);
            else
                items = context.InScope(left.TrimStart());
        }

        var matches = items.Where(item => item.Name.StartsWith(prefix, StringComparison.Ordinal))
            .DistinctBy(item => item.Name, StringComparer.Ordinal)
            .OrderBy(item => item.Name.StartsWith('_'))
            .ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.Name, StringComparer.Ordinal)
            .ToArray();
        return matches.Length == 0 ? null : new(start, end, prefix, matches);
    }

    // Custom lessons are immutable. Index eligible calls once, so backing up
    // or changing the prefix cannot change what a name refers to.
    private sealed class StrictContext
    {
        private readonly Dictionary<int, PythonSuggestion[]> menus = [];
        private readonly Stack<(int Indent, Dictionary<string, string> Names)> scopes = [];
        private Dictionary<string, string> names = new(StringComparer.Ordinal);
        private readonly List<Token> tokens = [];
        private readonly record struct Token(string Text, int Start, int Depth, int Open = -1);
        private string Word(int i) => i >= 0 && i < tokens.Count ? tokens[i].Text : "";
        private static bool IsName(string word) => word.Length > 0 && Identifier(word[0]);

        internal PythonSuggestion[] At(int start) => menus.GetValueOrDefault(start, []);

        internal StrictContext(string source)
        {
            var spans = PythonHighlight.For(source, "practice.py");
            int span = 0, indent = 0, formatted = 0;
            var opens = new Stack<int>();
            for (int i = 0; i < source.Length;)
            {
                while (span < spans.Length && spans[span].End <= i) span++;
                var paint = span < spans.Length && spans[span].Start == i ? spans[span] : null;
                char c = source[i];
                // The highlighter marks replacement delimiters in f-strings
                // as operators. Treat the entire literal as one opaque token.
                if (paint?.Kind == "operator" && c is '{' or '}')
                {
                    formatted += c == '{' ? 1 : -1;
                    i = paint.End;
                    continue;
                }
                if (formatted > 0 || paint?.Kind == "comment") { i = paint?.End ?? i + 1; continue; }
                if (c == '\\' && i + 1 < source.Length && source[i + 1] == '\n') { i += 2; continue; }
                if (c is '\n' or ';' && opens.Count == 0)
                {
                    Read(indent);
                    tokens.Clear();
                    i++;
                    continue;
                }
                if (char.IsWhiteSpace(c)) { i++; continue; }
                if (tokens.Count == 0) indent = i - CodeAssist.LineStart(source, i);
                int start = i++;
                string text;
                if (paint?.Kind == "string")
                {
                    i = paint.End;
                    if (span > 0 && spans[span - 1].Kind == "operator" && source[spans[span - 1].Start] == '}') continue;
                    text = c is 'b' or 'B' || c is 'r' or 'R' && source[start + 1] is 'b' or 'B' ? "#bytes" : "#str";
                }
                else if (paint?.Kind == "number")
                {
                    i = paint.End;
                    string number = source[start..i];
                    text = char.IsLetter(c) ? "?" : number[^1] is 'j' or 'J' ? "#complex" :
                        number.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? "#int" :
                        number.AsSpan().ContainsAny('.', 'e', 'E') ? "#float" : "#int";
                }
                else
                {
                    if (Identifier(c)) while (i < source.Length && Identifier(source[i])) i++;
                    else if (i < source.Length && source[i] == '=' && "=!<>:+-*/%&|^@".Contains(c)) i++;
                    text = source[start..i];
                }
                int open = -1;
                if (c is ')' or ']' or '}' && opens.Count > 0) open = opens.Pop();
                tokens.Add(new(text, start, opens.Count, open));
                if (c is '(' or '[' or '{') opens.Push(tokens.Count - 1);
            }
            Read(indent);
        }

        private void Read(int indent)
        {
            if (tokens.Count == 0) return;
            while (scopes.Count > 0 && indent <= scopes.Peek().Indent) names = scopes.Pop().Names;
            int first = Word(0) == "async" ? 1 : 0;
            if (Word(first) is "def" or "class")
            {
                names[Word(first + 1)] = "";
                scopes.Push((indent, names));
                names = new(names, StringComparer.Ordinal);
                int colon = tokens.FindIndex(t => t.Depth == 0 && t.Text == ":");
                if (colon < 0) return;
                if (Word(first) == "def")
                    for (int i = first + 3; i < colon; i++)
                        if (tokens[i].Depth == 1 && Word(i - 1) is "(" or "," or "*" && IsName(Word(i)))
                            names[Word(i)] = "";
                first = colon + 1;
            }
            if (Word(first) is "import" or "from")
            {
                int imports = tokens.FindIndex(t => t.Text == "import");
                if (imports < 0) return;
                for (int i = imports + 1; i < tokens.Count; i++)
                {
                    if (Word(i) == "*") names["*"] = "";
                    if (!IsName(Word(i)) || Word(i - 1) is not ("import" or "(" or ",")) continue;
                    string local = Word(i);
                    while (Word(i + 1) == ".") i += 2;
                    names[Word(i + 1) == "as" ? Word(i + 2) : local] = "";
                }
                return;
            }
            // Ambiguous bindings are deliberately unknown. Never inherit an
            // old type across a loop target, unpacking or reassignment.
            Dictionary<string, string> outer = null;
            for (int i = first; i < tokens.Count; i++)
            {
                if (Word(i) == "for")
                {
                    // A comprehension's iteration variable is local to it.
                    if (tokens[i].Depth > 0 && outer == null)
                    {
                        outer = names;
                        names = new(names, StringComparer.Ordinal);
                    }
                    for (int j = i + 1; j < tokens.Count && Word(j) != "in"; j++)
                        if (IsName(Word(j))) names[Word(j)] = "";
                }
                if (Word(i) is "as" or "del" or "global" or "nonlocal") names[Word(i + 1)] = "";
                if (Word(i) == ":=") names[Word(i - 1)] = "";
            }
            if (!tokens.Any(t => t.Text == "lambda")) IndexCalls(first);
            if (outer != null) names = outer;
            int assign = tokens.FindIndex(t => t.Depth == 0 && t.Text is
                "=" or "+=" or "-=" or "*=" or "/=" or "|=" or "%=" or "^=" or "&=" or "@=");
            if (assign < 0) return;
            int end = tokens.Count - 1;
            string type = TypeEndingAt(ref end);
            if (IsName(Word(first)) && (assign == first + 1 || Word(first + 1) == ":"))
                names[Word(first)] = Word(assign) == "=" && end == assign ? type : "";
            else
                for (int i = first; i < assign; i++)
                    if (IsName(Word(i)) && Word(i - 1) != ".") names[Word(i)] = "";
            for (int i = assign + 1; i < tokens.Count; i++)
                if (tokens[i].Depth == 0 && Word(i) == "=" && IsName(Word(i - 1))) names[Word(i - 1)] = "";
        }

        private void IndexCalls(int first)
        {
            PythonSuggestion[] builtins = null;
            for (int i = first; i < tokens.Count; i++)
            {
                string target = Word(i);
                if (!IsName(target) || Word(i + 1) != "(") continue;
                PythonSuggestion[] items;
                if (Word(i - 1) == ".")
                {
                    int receiver = i - 2;
                    items = PythonCompletionCatalog.StrictCalls(TypeEndingAt(ref receiver));
                }
                else
                {
                    if (names.ContainsKey("*") || names.ContainsKey(target)) continue;
                    items = builtins ??= PythonCompletionCatalog.StrictCalls("builtins")
                        .Where(item => !names.ContainsKey(item.Name)).ToArray();
                }
                if (items.Any(item => item.Name == target)) menus[tokens[i].Start] = items;
            }
        }

        private string TypeEndingAt(ref int i, int depth = 0)
        {
            if (i < 0 || depth > 16) return "";
            string last = Word(i);
            int close = i, open = tokens[i--].Open;
            if (last.StartsWith('#')) return last[1..];
            if (open < 0) return Word(i) == "." ? "" : names.GetValueOrDefault(last, "");
            i = open - 1;
            string prior = Word(i);
            bool postfix = (IsName(prior) && prior is not ("return" or "yield" or "in" or "if" or "else" or "or" or "and" or "not"))
                || prior is ")" or "]" or "}" or "?" || prior.StartsWith('#');
            if (last == "]") return !postfix && Word(open) == "[" ? "list" : "";
            if (last == "}" && Word(open) == "{")
            {
                if (close == open + 1 || Word(open + 1) == "*" && Word(open + 2) == "*") return "dict";
                for (int j = open + 1; j < close; j++)
                    if (tokens[j].Depth == tokens[open].Depth + 1 && Word(j) == ":") return "dict";
                return "set";
            }
            if (last != ")" || Word(open) != "(") return "";
            if (!postfix)
            {
                if (close == open + 1) return "tuple";
                bool comma = false;
                for (int j = open + 1; j < close; j++)
                {
                    if (tokens[j].Depth != tokens[open].Depth + 1) continue;
                    if (Word(j) == "for") return "";
                    if (Word(j) == ",") comma = true;
                }
                if (comma) return "tuple";
                int inner = close - 1;
                string value = TypeEndingAt(ref inner, depth + 1);
                return inner == open ? value : "";
            }
            if (!IsName(prior)) return "";
            i--;
            if (Word(i) == ".")
            {
                i--;
                string owner = TypeEndingAt(ref i, depth + 1);
                return (owner, prior) switch
                {
                    ("list" or "set" or "dict", "copy") => owner,
                    ("str", "split" or "rsplit" or "splitlines") => "list",
                    ("str", "lower" or "upper" or "strip" or "lstrip" or "rstrip" or "replace" or "join" or "title") => "str",
                    _ => ""
                };
            }
            if (names.ContainsKey(prior) || names.ContainsKey("*")) return "";
            return prior switch
            {
                "sorted" or "dir" => "list",
                "input" or "repr" or "format" => "str",
                "builtins" => "",
                _ => PythonCompletionCatalog.StrictCalls(prior).Length == 0 ? "" : prior
            };
        }
    }

    private sealed class SourceContext
    {
        private readonly string library;
        private readonly Dictionary<string, string> types = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Dictionary<string, PythonSuggestion>> classes = new(StringComparer.Ordinal);
        private readonly Dictionary<string, PythonSuggestion> names = new(StringComparer.Ordinal);
        private string currentClass;
        private int classIndent;

        internal SourceContext(string source, int rowStart, string library)
        {
            this.library = library;
            foreach (string row in source[..rowStart].Split('\n')) Read(row);
        }

        private bool Available(string name) =>
            (!name.StartsWith("numpy", StringComparison.Ordinal) || library == "numpy") &&
            (!name.StartsWith("matplotlib", StringComparison.Ordinal) || library == "matplotlib");

        private void Read(string row)
        {
            string trimmed = row.TrimStart();
            if (trimmed.Length == 0 || trimmed.StartsWith('#')) return;
            int indent = row.Length - trimmed.Length;
            if (currentClass != null && indent <= classIndent)
            {
                types.Remove("self");
                currentClass = null;
            }

            var import = Import().Match(trimmed);
            if (import.Success)
            {
                string module = import.Groups["module"].Value;
                string imported = import.Groups["member"].Value;
                string alias = import.Groups["alias"].Value;
                string full = module.Length > 0 ? module : import.Groups["from"].Value + "." + imported;
                if (!Available(full)) return;
                string local = alias.Length > 0 ? alias : module.Length > 0 ? module.Split('.')[0] : imported;
                types[local] = module.Length > 0 && alias.Length == 0 ? local : full;
                string kind = imported.Length == 0 ? "module" :
                    PythonCompletionCatalog.For(import.Groups["from"].Value).FirstOrDefault(item => item.Name == imported)?.Kind ?? "class";
                names[local] = new(local, kind);
                return;
            }

            var definition = Definition().Match(trimmed);
            if (definition.Success)
            {
                string name = definition.Groups["name"].Value;
                if (definition.Groups["kind"].Value == "class")
                {
                    currentClass = name;
                    classIndent = indent;
                    classes[name] = new(StringComparer.Ordinal);
                    types["self"] = name;
                    names[name] = new(name, "class");
                }
                else if (currentClass != null)
                    classes[currentClass][name] = new(name, "method");
                else
                    names[name] = new(name, "function");

                foreach (string parameter in trimmed.Split(','))
                {
                    var annotated = AnnotatedArgument().Match(parameter + ",");
                    if (annotated.Success)
                        types[annotated.Groups["name"].Value] = Expand(annotated.Groups["type"].Value);
                    else
                    {
                        var simple = Assignment().Match(parameter.Trim().TrimEnd(')', ':'));
                        if (simple.Success && simple.Groups["type"].Success)
                            types[simple.Groups["names"].Value] = Expand(simple.Groups["type"].Value);
                    }
                }
                return;
            }

            if (currentClass != null && trimmed.StartsWith("self.", StringComparison.Ordinal))
            {
                var member = Assignment().Match(trimmed[5..]);
                if (member.Success)
                {
                    string name = member.Groups["names"].Value;
                    classes[currentClass][name] = new(name, "property");
                }
                return;
            }

            var assignment = Assignment().Match(trimmed);
            if (!assignment.Success) return;
            var assigned = assignment.Groups["names"].Value.Split(',').Select(name => name.Trim()).ToArray();
            string value = assignment.Groups["value"].Value;
            string type = assignment.Groups["type"].Value;
            if (assigned.Length == 2 && Call().Match(value) is { Success: true } call &&
                Expand(call.Groups["call"].Value) == "matplotlib.pyplot.subplots")
            {
                Set(assigned[0], "matplotlib.figure.Figure");
                Set(assigned[1], "matplotlib.axes.Axes");
            }
            else if (assigned.Length == 1)
                Set(assigned[0], type.Length == 0 ? TypeOf(value) : Expand(type));
            else
                foreach (string name in assigned) Set(name, "");
        }

        private void Set(string name, string type)
        {
            if (type.Length > 0) types[name] = type;
            else types.Remove(name);
            if (currentClass != null) classes[currentClass][name] = new(name, "property");
            else names[name] = new(name, "variable");
        }

        private string Expand(string name)
        {
            int dot = name.IndexOf('.');
            string first = dot < 0 ? name : name[..dot];
            return types.TryGetValue(first, out string type) ? type + name[first.Length..] : name;
        }

        private string TypeOf(string value)
        {
            if (value.Length == 0) return "";
            if (value[0] == '[') return "list";
            if (value[0] == '(') return "tuple";
            if (value[0] == '{') return value.Contains(':') || value.StartsWith("{}") ? "dict" : "set";
            if (value[0] is '\'' or '"' || value.Length > 1 && value[0] is 'f' or 'r' && value[1] is '\'' or '"') return "str";
            if (value.Length > 1 && value[0] == 'b' && value[1] is '\'' or '"') return "bytes";
            if (char.IsDigit(value[0])) return value.Contains('.') ? "float" : "int";
            var call = Call().Match(value);
            if (!call.Success)
                return types.GetValueOrDefault(value.Trim(), "");
            string name = Expand(call.Groups["call"].Value);
            if (classes.ContainsKey(name) || PythonCompletionCatalog.For(name).Length != 0 && !name.StartsWith("numpy.", StringComparison.Ordinal))
                return name;
            return name switch
            {
                "open" or "pathlib.Path.open" => "io.TextIOWrapper",
                "pathlib.Path.absolute" or "pathlib.Path.resolve" or "pathlib.Path.with_name" or
                    "pathlib.Path.with_suffix" => "pathlib.Path",
                "str.capitalize" or "str.casefold" or "str.format" or "str.join" or "str.lower" or "str.lstrip" or
                    "str.replace" or "str.rstrip" or "str.strip" or "str.title" or "str.upper" => "str",
                "list.copy" or "str.split" or "str.rsplit" or "str.splitlines" or "sorted" => "list",
                "numpy.random.default_rng" => "numpy.random.Generator",
                "numpy.random.Generator.integers" or "numpy.random.Generator.normal" or "numpy.random.Generator.random" =>
                    "numpy.ndarray",
                "numpy.ndarray.astype" or "numpy.ndarray.clip" or "numpy.ndarray.copy" or "numpy.ndarray.flatten" or
                    "numpy.ndarray.ravel" or "numpy.ndarray.reshape" or "numpy.ndarray.round" or "numpy.ndarray.squeeze" or
                    "numpy.ndarray.transpose" or "numpy.fft.fft" or "numpy.fft.rfft" => "numpy.ndarray",
                "numpy.ndarray" or "numpy.array" or "numpy.asarray" or "numpy.arange" or "numpy.linspace" or
                    "numpy.zeros" or "numpy.ones" or "numpy.empty" or "numpy.full" or "numpy.eye" or
                    "numpy.concatenate" or "numpy.stack" or "numpy.abs" or "numpy.gradient" or "numpy.sin" or
                    "numpy.cos" or "numpy.sort" or "numpy.unique" => "numpy.ndarray",
                "matplotlib.pyplot.figure" => "matplotlib.figure.Figure",
                "matplotlib.figure.Figure.add_axes" or "matplotlib.figure.Figure.add_subplot" or
                    "matplotlib.figure.Figure.gca" => "matplotlib.axes.Axes",
                "matplotlib.pyplot.axes" or "matplotlib.pyplot.subplot" or "matplotlib.pyplot.gca" => "matplotlib.axes.Axes",
                _ => ""
            };
        }

        internal IEnumerable<PythonSuggestion> AfterDot(string receiver)
        {
            if (receiver.Length == 0) return [];
            string type;
            switch (receiver[^1])
            {
                case '\'':
                case '"': type = "str"; break;
                case ']':
                    int square = receiver.LastIndexOf('[');
                    if (square > 0 && (Identifier(receiver[square - 1]) || receiver[square - 1] is ']' or ')')) return [];
                    type = "list"; break;
                case '}':
                    int curly = receiver.LastIndexOf('{');
                    type = curly >= 0 ? TypeOf(receiver[curly..]) : "";
                    break;
                case ')':
                    int open = receiver.LastIndexOf('(');
                    if (open < 0) return [];
                    var callee = Receiver().Match(receiver[..open]);
                    type = TypeOf(callee.Success ? receiver[callee.Index..] : receiver[open..]);
                    break;
                default:
                    var match = Receiver().Match(receiver);
                    type = match.Success ? Expand(match.Value) : "";
                    break;
            }
            if (!Available(type)) return [];
            if (classes.TryGetValue(type, out var members)) return members.Values;
            return PythonCompletionCatalog.For(type);
        }

        internal IEnumerable<PythonSuggestion> InScope(string left)
        {
            var import = Import().Match(left + "x");
            if (left.StartsWith("import ", StringComparison.Ordinal) || left.StartsWith("from ", StringComparison.Ordinal))
            {
                if (import.Groups["from"].Success)
                    return PythonCompletionCatalog.For(import.Groups["from"].Value);

                return new[] { "argparse", "collections", "configparser", "csv", "datetime", "io", "itertools",
                    "json", "math", "pathlib", "unittest", library }.Where(name => name != "python")
                    .Select(name => new PythonSuggestion(name, "module"));
            }
            return names.Values.Concat(PythonCompletionCatalog.For("builtins"));
        }
    }
}
