// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections;
using System.Resources;

namespace System.Windows.Forms.Tests;

public class ResXTests
{
    [Fact]
    public void Writer_And_Reader_RoundTrip()
    {
        using MemoryStream stream = new();
        using (ResXResourceWriter writer = new(stream))
        {
            writer.AddResource("Title", "Hello");
            writer.AddResource("Location", new Point(3, 4));
            writer.AddResource("Size", new Size(30, 40));
            writer.AddResource("Bytes", new byte[] { 1, 2, 3 });
            writer.AddResource(new ResXDataNode("Commented", "value") { Comment = "a comment" });
            writer.Generate();
        }

        byte[] data = stream.ToArray(); // The writer closes the stream.
        Dictionary<string, object?> values = [];
        using (ResXResourceReader reader = new(new MemoryStream(data)))
        {
            foreach (DictionaryEntry entry in reader)
            {
                values[(string)entry.Key] = entry.Value;
            }
        }

        Assert.Equal("Hello", values["Title"]);
        Assert.Equal(new Point(3, 4), values["Location"]);
        Assert.Equal(new Size(30, 40), values["Size"]);
        Assert.Equal(new byte[] { 1, 2, 3 }, values["Bytes"]);
        Assert.Equal("value", values["Commented"]);

        using ResXResourceReader nodes = new(new MemoryStream(data)) { UseResXDataNodes = true };
        foreach (DictionaryEntry entry in nodes)
        {
            ResXDataNode node = (ResXDataNode)entry.Value!;
            if (node.Name == "Commented")
            {
                Assert.Equal("a comment", node.Comment);
            }
        }
    }
}
