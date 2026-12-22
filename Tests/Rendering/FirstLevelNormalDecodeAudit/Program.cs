using System.Security.Cryptography;
using System.Text.Json;
using Luo.Rendering;

if (args.Length != 2) throw new ArgumentException("Expected input PNG and new RGBA output");
var image = ImageDecoder.Decode(args[0]);
using (var output = new FileStream(args[1], FileMode.CreateNew, FileAccess.Write))
    output.Write(image.Rgba);
Console.WriteLine(JsonSerializer.Serialize(new
{
    image.Width,
    image.Height,
    Sha256 = Convert.ToHexString(SHA256.HashData(image.Rgba))
}));
