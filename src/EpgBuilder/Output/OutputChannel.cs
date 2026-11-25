using EpgBuilder.Matching;

namespace EpgBuilder.Output;

/// <summary>A &lt;channel&gt; in the generated XMLTV file. Several provider streams can point to it.</summary>
public sealed class OutputChannel(string id, LogicalChannel logical)
{
    public string Id { get; } = id;
    public LogicalChannel Logical { get; } = logical;
    public List<string> DisplayNames { get; } = new();
    public string? Icon { get; set; }

    public void AddName(string name)
    {
        name = name.Trim();
        if (name.Length > 0 && !DisplayNames.Contains(name, StringComparer.Ordinal)) DisplayNames.Add(name);
    }
}
