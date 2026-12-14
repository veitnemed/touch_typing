using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

// Read only the authored examples, never the command buffer, the output or
// the history. Store operation shapes, not a path, a request or a file name.
internal sealed partial class FieldTerminal
{
    // Another valid command can satisfy a later goal before the current
    // one. Respect that result without erasing difficulty at this position.
    internal bool ConfirmedInstruction(int position)
    {
        var step = instructions[position];
        return step.Observation ? observations.Contains(position) :
            goals[step.GoalIndex].Check() || step.Ready?.Invoke() == true;
    }

    private LiveOpportunity[] practicePlan;
    internal LiveOpportunity[] Opportunities => practicePlan ??= Describe(
        course?.Examples ?? instructions.Select(step => step.Line), windows);

    // The F7 walkthrough can suggest optional source reads. An actual
    // attempt at the visible goal must not be attributed to an unseen read.
    private Instruction SubmittedInstruction(Instruction current, string submitted)
    {
        if (!current.Observation) return current;
        string role = LiveSkillMap.Shell(submitted, windows).Id;
        Instruction read = null;
        Instruction action = null;
        for (int i = 0; i < instructions.Count; i++)
        {
            var step = instructions[i];
            if (step.GoalIndex != current.GoalIndex || observations.Contains(i) || step.Ready?.Invoke() == true)
                continue;
            if (step.Observation)
            {
                if (Opportunities[i].Operation?.Id != role) continue;
                if (step.Line.Equals(submitted.Trim(), windows ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                    return step;
                read ??= step;
            }
            else action ??= step;
        }
        return read ?? action ?? current;
    }

    private LiveOpportunity[] Describe(IEnumerable<string> examples, bool windows)
    {
        var result = new List<LiveOpportunity>();
        string lastWrite = null;
        foreach (string line in examples)
        {
            var operations = LiveSkillMap.ShellOperations(line, windows).ToArray();
            var roles = operations.Select(op => op.Id).ToArray();
            string role = LiveSkillMap.Shell(line, windows).Id;
            // Group a pipe and a direct search by what the learner is
            // trying to retrieve. Keep append and overwrite distinct.
            if (roles.Contains("grep")) role = "grep";
            else if (roles.Contains("unique")) role = "unique";
            else if (roles.Contains("measure")) role = "measure";
            else if (roles.Contains("append")) role = "append";
            else if (roles.Contains("redirect")) role = "redirect";
            // A quoted search pattern says nothing about whether the path
            // also has to be quoted. Use the actual lesson's source path.
            string source = course?.SearchPath(result.Count);
            string place = source ?? line;
            string path = place.Contains("../") || place.Contains(@"..\") || place.EndsWith(" ..", StringComparison.Ordinal)
                ? "parent" : place.Contains('/') || place.Contains('\\') ? "nested" : "local";
            string mode = line.Contains(" -F ", StringComparison.Ordinal) ||
                          line.Contains(" -SimpleMatch", StringComparison.OrdinalIgnoreCase) ? "literal" :
                line.Contains(" -i ", StringComparison.Ordinal) ? "ignore-case" : "normal";
            bool needsQuotes = source != null ? source.Contains(' ') : line.Contains('\'') || line.Contains('"');
            string syntax = needsQuotes ? "quoted" : "plain";
            string command = VirtualTerminal.FieldVerb(line.Split(' ', 2)[0], windows) switch
            {
                "pwd" or "get-location" => "where",
                "ls" or "dir" or "get-childitem" => "list",
                "cd" or "set-location" => "change",
                _ => role
            };
            // Reading a directory is not a successful retry of changing it.
            // Likewise, finding a word must not cancel trouble with a literal
            // phrase just because both are labelled "search" in the report.
            string skill = role switch
            {
                "location" => role + "-" + command,
                "grep" when mode == "literal" => "grep-literal",
                _ => role
            };
            var condition = $"{string.Join('+', roles)}/{command}/{path}/{syntax}/{mode}";
            // Appending to the original and extending our own last output
            // involve different decisions. Unrelated prior actions, such as
            // typing another word in a search, are not a new condition.
            if (role == "append")
                condition += "/" + (lastWrite ?? "original");
            lastWrite = role is "redirect" or "append" ? role : null;
            var operation = operations.FirstOrDefault(op => op.Id == role);
            if (operation.Id == null) operation = LiveSkillMap.Shell(line, windows);
            result.Add(new(skill, condition, result.Count, operation));
        }
        return result.ToArray();
    }
}
