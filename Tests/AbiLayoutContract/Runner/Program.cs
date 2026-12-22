using System.Reflection;
using System.Runtime.InteropServices;

if (args.Length != 1) throw new ArgumentException("Provide native layout file.");
var assemblies = new[] { Assembly.Load("Luo.Rendering"), Assembly.Load("Luo.Physics") };
int types = 0, fields = 0, errors = 0;
foreach (string line in File.ReadLines(args[0]))
{
    string[] parts = line.Split('\t');
    Type type = assemblies.Select(a => a.GetType(parts[0])).OfType<Type>().Single();
    int nativeSize = int.Parse(parts[1]), managedSize = Marshal.SizeOf(type);
    if (nativeSize != managedSize)
    {
        Console.Error.WriteLine($"SIZE {type.FullName}: C++ {nativeSize}, C# {managedSize}");
        errors++;
    }
    foreach (string field in parts.Skip(2))
    {
        string[] pair = field.Split(':');
        int native = int.Parse(pair[1]), managed = checked((int)Marshal.OffsetOf(type, pair[0]));
        if (native != managed)
        {
            Console.Error.WriteLine($"OFFSET {type.FullName}.{pair[0]}: C++ {native}, C# {managed}");
            errors++;
        }
        fields++;
    }
    Console.WriteLine($"CHECK {type.FullName} size {nativeSize}, {parts.Length - 2} fields");
    types++;
}
Console.WriteLine($"Checked {types} structures, {fields} fields, {errors} mismatches.");
return errors == 0 && types == 14 ? 0 : 1;
