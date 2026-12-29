using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace TouchTypingStudio;

internal sealed record PythonSuggestion(string Name, string Kind);
internal sealed record PythonCompletionMatch(int Start, int End, string Prefix, PythonSuggestion[] Items);

internal sealed partial class PythonCompletion(string library)
{
    internal string SelectedLibrary { get; } = Library(library);
    private SourceContext context;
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
            PythonHighlight.For(source, "practice.py").Any(span => span.Start <= position && position < span.End &&
                span.Kind is "comment" or "string" or "number")) return null;

        int rowStart = CodeAssist.LineStart(source, position);
        int start = position;
        while (start > rowStart && Identifier(source[start - 1])) start--;
        if (char.IsDigit(source[start])) return null;
        int end = position + 1;
        while (end < source.Length && Identifier(source[end])) end++;
        string prefix = source[start..position];

        IEnumerable<PythonSuggestion> items;
        string left = source[rowStart..start];
        if (position == start && !left.EndsWith('.')) return null;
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

        var matches = items.Where(item => item.Name.StartsWith(prefix, StringComparison.Ordinal))
            .DistinctBy(item => item.Name, StringComparer.Ordinal)
            .OrderBy(item => item.Name.StartsWith('_'))
            .ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.Name, StringComparer.Ordinal)
            .ToArray();
        return matches.Length == 0 ? null : new(start, end, prefix, matches);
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
