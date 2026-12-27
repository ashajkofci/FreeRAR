using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace FreeRAR;

// The same Markdown file is readable on GitHub and embedded in FreeRAR.exe.
// Level 2 starts a chapter, level 3 a child topic, level 4 an in-page heading.
internal sealed class ManualTopic
{
    internal static readonly Regex Inline = new(@"\*\*(.+?)\*\*|`([^`]+)`");
    readonly List<string> lines = new();
    readonly List<string> related = new();
    public string Id { get; }
    public string Name { get; }
    public string Title { get; }
    public ManualTopic Parent { get; }
    public IReadOnlyList<string> Lines => lines;
    public IReadOnlyList<string> Related => related;
    string index;

    ManualTopic(string name, ManualTopic parent)
    {
        Name = name;
        Id = name.ToLowerInvariant().Replace(' ', '-');
        Title = L.T(name);
        Parent = parent;
    }

    static string Localize(string line)
    {
        if (L.Code == "en") return line;
        if (line.StartsWith("#### ")) return "#### " + L.T(line.Substring(5));
        // Keep the instructions readable alongside the actual localized commands.
        return Inline.Replace(L.T(line), match =>
        {
            if (!match.Groups[1].Success) return match.Value;
            var path = match.Groups[1].Value.Split(new[] { " → " }, StringSplitOptions.None);
            return "**" + string.Join(" → ", path.Select(L.T)) + "**";
        });
    }

    public static List<ManualTopic> Load()
    {
        using var input = typeof(ManualTopic).Assembly.GetManifestResourceStream("FreeRAR.UserGuide.md");
        using var reader = new StreamReader(input);
        var topics = new List<ManualTopic>();
        ManualTopic current = null, chapter = null;
        while (reader.ReadLine() is string line)
        {
            if (line.StartsWith("## ") || line.StartsWith("### "))
            {
                bool child = line.StartsWith("### ");
                current = new ManualTopic(line.Substring(child ? 4 : 3), child ? chapter : null);
                if (!child) chapter = current;
                topics.Add(current);
            }
            else if (current != null && line.StartsWith("["))
            {
                foreach (Match link in Regex.Matches(line, @"\]\(#([a-z0-9-]+)\)"))
                    current.related.Add(link.Groups[1].Value);
            }
            else if (current != null) current.lines.Add(Localize(line));
        }
        foreach (var topic in topics)
        {
            string body = string.Join("\n", topic.lines);
            topic.index = topic.Name + "\n" + topic.Title + "\n" + Inline.Replace(body, "$1$2");
        }
        return topics;
    }

    public static IEnumerable<ManualTopic> Search(IEnumerable<ManualTopic> topics, string[] terms)
    {
        if (terms.Length == 0) return topics;
        int Relevance(ManualTopic topic)
        {
            int score = 0;
            foreach (string term in terms)
            {
                if (term.Length == 0) continue;
                int offset = topic.index.IndexOf(term, StringComparison.OrdinalIgnoreCase);
                if (offset < 0) return 0;
                if (offset < topic.Name.Length + topic.Title.Length + 1) score += 100;
                while (offset >= 0)
                {
                    score++;
                    offset = topic.index.IndexOf(term, offset + term.Length, StringComparison.OrdinalIgnoreCase);
                }
            }
            return score;
        }
        return topics.Select(t => (topic: t, score: Relevance(t))).Where(x => x.score > 0)
            .OrderByDescending(x => x.score).Select(x => x.topic);
    }
}
