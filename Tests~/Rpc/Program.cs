using PMR;

static void Require(bool value, string message)
{ if (!value) throw new InvalidOperationException(message); }

static void Wire<T>(T value)
{
    var typed = new PMR_BinaryWriter(); var legacy = new PMR_BinaryWriter();
    PMR_NetSerializer.Write(value, typed); PMR_NetSerializer.Write((object)value, legacy);
    Require(typed.ToArray().SequenceEqual(legacy.ToArray()), "Wire bytes differ for " + typeof(T));
}

Wire(int.MinValue); Wire(uint.MaxValue); Wire(long.MinValue); Wire(ulong.MaxValue);
Wire((short)-19); Wire((ushort)60000); Wire((sbyte)-4); Wire((byte)255); Wire(true);
Wire(-0.0f); Wire(float.PositiveInfinity); Wire(double.NaN); Wire("中文\0RPC🙂");
Wire<string>(null); Wire(new byte[] { 0, 1, 255 }); Wire<byte[]>(null);
PMR_NetSerializer.RegisterArray<int>();
Wire(new[] { 1, -2, 3 });
var arrayWriter = new PMR_BinaryWriter(); PMR_NetSerializer.Write(new[] { 1, -2, 3 }, arrayWriter);
Require(PMR_NetSerializer.Read<int[]>(new PMR_BinaryReader(arrayWriter.ToArray())).SequenceEqual(new[] { 1, -2, 3 }), "Array roundtrip");

int oldWrites = 0, oldReads = 0;
PMR_NetSerializer.Register<Payload>((p, w) => { oldWrites++; w.WriteInt(p.Number); }, r => { oldReads++; return new Payload { Number = r.ReadInt() }; });
var writer = new PMR_BinaryWriter();
PMR_NetSerializer.Write(new Payload { Number = 18 }, writer);
Require(PMR_NetSerializer.Read<Payload>(new PMR_BinaryReader(writer.ToArray())).Number == 18, "Custom struct roundtrip");
Require(oldWrites == 1 && oldReads == 1, "Custom codec selected");
PMR_NetSerializer.Register<Payload>((p, w) => w.WriteInt(p.Number + 100), r => new Payload { Number = r.ReadInt() - 100 });
writer.Clear(); PMR_NetSerializer.Write(new Payload { Number = 23 }, writer);
Require(PMR_NetSerializer.Read<Payload>(new PMR_BinaryReader(writer.ToArray())).Number == 23, "Codec replacement");
Require(writer.ToArray().SequenceEqual(new byte[] { 1, 0, 0, 0, 123 }), "Replacement writer used");

PMR_NetSerializer.Register<int?>((p, w) => w.WriteInt(p.Value + 100), r => r.ReadInt() - 100);
Wire<int?>(null); Wire<int?>(17);
// Nullable values box as their underlying runtime type: preserve the old object route.
writer.Clear(); PMR_NetSerializer.Write<int?>(null, writer);
Require(writer.ToArray().SequenceEqual(new byte[] { 0 }), "Nullable null marker");

PMR_NetSerializer.Register<BasePayload>((p, w) => w.WriteInt(p.Number), r => new BasePayload { Number = r.ReadInt() });
PMR_NetSerializer.Register<DerivedPayload>((p, w) => w.WriteInt(p.Number + 200), r => new DerivedPayload { Number = r.ReadInt() - 200 });
Wire<BasePayload>(new DerivedPayload { Number = 7 });

PMR_RuntimeRegistry.Reset();
Require(!PMR_NetSerializer.IsSupported<Payload>() && !PMR_NetSerializer.IsSupported<int[]>(), "Reset removes custom codecs");
writer.Clear(); PMR_NetSerializer.Write(new Payload { Number = 31 }, writer);
Require(writer.ToArray()[1] == 0, "Reset invalidates typed cache and selects JSON fallback");
Require(PMR_NetSerializer.Read<Payload>(new PMR_BinaryReader(writer.ToArray())).Number == 31, "Fallback after reset");
Require(oldWrites == 1 && oldReads == 1, "Reset never calls old custom codec");
Require(PMR_NetSerializer.IsSupported<int>(), "Reset restores builtins");
Wire(123);

var bounded = new PMR_BinaryReader(new byte[256], 0, 1);
bounded.ReadByte();
bool rejected = false;
try { bounded.ReadInt(); } catch (InvalidOperationException) { rejected = true; }
Require(rejected && bounded.Position == 1, "Pooled reader rejects stale bytes beyond payload");

writer.Clear(); PMR_NetSerializer.Write(7, writer);
var reader = new PMR_BinaryReader(writer.GetBuffer(), 0, writer.Length);
for (int i = 0; i < 100; i++) { writer.Clear(); PMR_NetSerializer.Write(i, writer); reader.Reset(); PMR_NetSerializer.Read<int>(reader); }
long before = GC.GetAllocatedBytesForCurrentThread();
for (int i = 0; i < 10000; i++) { writer.Clear(); PMR_NetSerializer.Write(i, writer); reader.Reset(); PMR_NetSerializer.Read<int>(reader); }
long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
Require(allocated == 0, "Warmed int codec allocated " + allocated);
Console.WriteLine("PASS: legacy wire bytes, null/nullable/polymorphic dispatch, custom codec replacement, registry reset, arrays, bounded pooled readers; 10000 int writes/reads allocated " + allocated + " bytes.");

public struct Payload { public int Number; }
public class BasePayload { public int Number; }
public class DerivedPayload : BasePayload { }
