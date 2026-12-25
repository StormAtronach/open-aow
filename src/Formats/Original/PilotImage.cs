using Aow.Formats.Json;
using Aow.Formats.Schema;
using Aow.Formats.Tree;

namespace Aow.Formats.Original;

/// <summary>
/// The document of one object image under a named class, and the image of one such document, over
/// the same two backends the file profiles use. Tests call it. It is not part of the public
/// format API.
/// </summary>
internal static class PilotImage
{
    public static JsonObject Decode(byte[] image, string className, string engine = "game")
    {
        FormatSchema schema = FormatSchema.Current;
        SchemaClass classValue = schema.Get(className);
        return DocumentBackend.Write(ImageTree.Read(image, classValue, schema, engine), classValue, schema, engine);
    }

    public static byte[] Encode(JsonObject objectValue, string className, string engine = "game")
    {
        FormatSchema schema = FormatSchema.Current;
        SchemaClass classValue = schema.Get(className);
        // The class and the slot of an object belong to its holder, and the caller names the class.
        JsonObject body = new() { Span = objectValue.Span };
        body.Members.AddRange(objectValue.Members.Where(static member => member.Name is not ("$class" or "$slot")));
        return ImageTree.Write(DocumentBackend.Read(body, classValue, schema, engine), classValue, schema, engine);
    }
}
