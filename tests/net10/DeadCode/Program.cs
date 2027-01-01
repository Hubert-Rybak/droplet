using Mono.Cecil;
using Mono.Cecil.Cil;
using static Mono.Cecil.Cil.OpCodes;

// The C# compiler usually strips dead source. Keep a real sequence point
// and its decision in the test copy, but make both paths unreachable.
var path = args[0];
using var module = ModuleDefinition.ReadModule(path, new ReaderParameters { InMemory = true });
using var pdb = new MemoryStream(File.ReadAllBytes(Path.ChangeExtension(path, ".pdb")));
module.ReadSymbols(new PortablePdbReaderProvider().GetSymbolReader(module, pdb));
var body = module.GetType("Shipping.Generated").Methods.Single(m => m.Name == "Id").Body;
var il = body.GetILProcessor();
var entry = body.Instructions[0];
if (body.Instructions.All(i => i.OpCode.FlowControl != FlowControl.Cond_Branch))
    throw new InvalidOperationException("No decision in fixture");
il.InsertBefore(entry, il.Create(Ldc_I4_0));
il.InsertBefore(entry, il.Create(Ret));
module.Write(path, new WriterParameters { WriteSymbols = true, SymbolWriterProvider = new PortablePdbWriterProvider() });
