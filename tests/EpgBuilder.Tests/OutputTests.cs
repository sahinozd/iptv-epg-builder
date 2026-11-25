using System.Text;
using System.Xml;
using EpgBuilder.Output;

namespace EpgBuilder.Tests;

public class OutputTests
{
    private static string Write(string body, params string[] strip)
    {
        var sb = new StringBuilder();
        using (var w = XmlWriter.Create(sb, new XmlWriterSettings { ConformanceLevel = ConformanceLevel.Fragment, OmitXmlDeclaration = true }))
        {
            w.WriteStartElement("programme");
            OutputWriter.WriteBody(w, body, strip.ToHashSet());
            w.WriteEndElement();
        }
        return sb.ToString();
    }

    [Fact]
    public void Strips_listed_elements_and_keeps_the_rest()
    {
        var xml = Write("""<title lang="nl">Journaal</title><credits><actor>A &amp; B</actor></credits><desc>Nieuws &lt;live&gt;</desc><icon src="x.jpg" />""",
            "credits", "icon");
        Assert.Equal("""<programme><title lang="nl">Journaal</title><desc>Nieuws &lt;live&gt;</desc></programme>""", xml);
    }

    [Fact]
    public void Broken_body_is_kept_as_is() =>
        Assert.Contains("<title>Oops", Write("<title>Oops", "credits"));
}
