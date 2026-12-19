using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.Serialization;
using System.Text;
using System.Windows.Forms;

// Four 16x16 pictures (the customer tiers of CustomerDesk) in an ImageList.
Environment.SetEnvironmentVariable("WINFORMS_NT_PLATFORM", "headless");
using var list = new ImageList { ColorDepth = ColorDepth.Depth32Bit, ImageSize = new Size(16, 16) };
foreach (Color color in new[] { Color.Goldenrod, Color.LightSteelBlue, Color.Silver, Color.Peru, Color.SteelBlue })
{
    var bitmap = new Bitmap(16, 16);
    using (Graphics g = Graphics.FromImage(bitmap))
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);
        using var brush = new SolidBrush(color);
        g.FillEllipse(brush, 1, 1, 13, 13);
        using var pen = new Pen(ControlPaint.Dark(color));
        g.DrawEllipse(pen, 1, 1, 13, 13);
    }

    list.Images.Add(bitmap);
}

// The "Data" value of ImageListStreamer's serialization: the image list stream ("MSFt" + run-length encoded).
var info = new SerializationInfo(typeof(ImageListStreamer), new FormatterConverter());
list.ImageStream!.GetObjectData(info, new StreamingContext(StreamingContextStates.All));
byte[] data = (byte[])info.GetValue("Data", typeof(byte[]))!;

// The record stream BinaryFormatter writes for it ([MS-NRBF]).
using var stream = new MemoryStream();
using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
{
    writer.Write((byte)0);                      // SerializedStreamHeader
    writer.Write(1);                            //   root object id
    writer.Write(-1);                           //   header id
    writer.Write(1);                            //   major version
    writer.Write(0);                            //   minor version
    writer.Write((byte)12);                     // BinaryLibrary
    writer.Write(2);                            //   library id
    writer.Write("System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089");
    writer.Write((byte)5);                      // ClassWithMembersAndTypes
    writer.Write(1);                            //   object id
    writer.Write("System.Windows.Forms.ImageListStreamer");
    writer.Write(1);                            //   member count
    writer.Write("Data");
    writer.Write((byte)7);                      //   BinaryType: PrimitiveArray
    writer.Write((byte)2);                      //   PrimitiveType: Byte
    writer.Write(2);                            //   library id
    writer.Write((byte)9);                      // MemberReference
    writer.Write(3);                            //   to object 3
    writer.Write((byte)15);                     // ArraySinglePrimitive
    writer.Write(3);                            //   object id
    writer.Write(data.Length);
    writer.Write((byte)2);                      //   PrimitiveType: Byte
    writer.Write(data);
    writer.Write((byte)11);                     // MessageEnd
}

string path = args.Length > 0
    ? args[0]
    : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../apps/CustomerDesk/Resources/imagelist.bin"));
File.WriteAllBytes(path, stream.ToArray());
Console.WriteLine($"{path}: {stream.Length} bytes ({list.Images.Count} images, {data.Length} bytes of image list stream)");
