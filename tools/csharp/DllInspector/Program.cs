using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Runtime.Loader;
using Mono.Cecil;
using SRM = System.Reflection.Metadata;

string optDll = @"C:\Users\Администратор\.gemini\antigravity\brain\fe138566-ec40-4ea7-a7de-29e6f4fe24c0\scratch\android_port\OptimizerAndroid\bin\Release\net9.0\PvZ_034_Optimizer.dll";
string origDll = @"C:\Users\Администратор\.gemini\antigravity\brain\fe138566-ec40-4ea7-a7de-29e6f4fe24c0\scratch\android_port\apk_PvZ.dll";
string patchedDll = @"C:\Users\Администратор\.gemini\antigravity\brain\fe138566-ec40-4ea7-a7de-29e6f4fe24c0\scratch\android_port\apk_PvZ_patched.dll";
string arm64Refs = @"C:\Users\Администратор\.gemini\antigravity\brain\fe138566-ec40-4ea7-a7de-29e6f4fe24c0\scratch\android_port\arm64_refs";

void DumpStateMachines(string label, string path)
{
    Console.WriteLine("=== " + label + " ===");
    using var asm = AssemblyDefinition.ReadAssembly(path);
    Console.WriteLine("AssemblyRefs:");
    foreach (var r in asm.MainModule.AssemblyReferences)
        Console.WriteLine("  " + r.FullName);

    foreach (var typeName in new[] { "PvZ_034_Optimizer.StartupOptimizer", "PvZ_034_Optimizer.StartupNoticeManager" })
    {
        var top = asm.MainModule.Types.FirstOrDefault(t => t.FullName == typeName);
        if (top == null) { Console.WriteLine($"MISSING {typeName}"); continue; }
        Console.WriteLine($"Top: {top.FullName} base={top.BaseType?.FullName} methods={top.Methods.Count}");
        foreach (var nt in top.NestedTypes)
        {
            Console.WriteLine($"Nested: {nt.FullName} base={nt.BaseType?.FullName} ifaces=[{string.Join(",", nt.Interfaces.Select(i => i.InterfaceType.FullName))}]");
            foreach (var m in nt.Methods)
                Console.WriteLine($"  Method: {m.Name} attrs={m.Attributes} overrides=[{string.Join(",", m.Overrides.Select(o => o.FullName))}]");
        }
    }
}

DumpStateMachines("OptimizerAndroid (compiled)", optDll);
DumpStateMachines("apk_PvZ_patched (cloned)", patchedDll);

using (var aOrig = AssemblyDefinition.ReadAssembly(origDll))
using (var aPatched = AssemblyDefinition.ReadAssembly(patchedDll))
{
    var origRefs = aOrig.MainModule.AssemblyReferences.Select(r => r.FullName).ToHashSet();
    var patchedRefs = aPatched.MainModule.AssemblyReferences.Select(r => r.FullName).ToList();
    var extraRefs = patchedRefs.Where(r => !origRefs.Contains(r)).ToList();
    Console.WriteLine($"Extra AssemblyRefs vs apk_PvZ_orig: count={extraRefs.Count} [{string.Join("; ", extraRefs)}]");
    var dupRefs = patchedRefs.GroupBy(r => r).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
    Console.WriteLine($"Duplicate AssemblyRefs: count={dupRefs.Count}");
}

// Full Cecil Metadata + VTable/Interface + MemberRef resolution check (against arm64_refs)
Console.WriteLine("=== Full Cecil Reference & Interface Override Verification ===");
var cecilRes = new DefaultAssemblyResolver();
cecilRes.AddSearchDirectory(arm64Refs);
using (var aPat = AssemblyDefinition.ReadAssembly(patchedDll, new ReaderParameters { AssemblyResolver = cecilRes }))
{
    var mod = aPat.MainModule;
    Console.WriteLine($"Arch={mod.Architecture}, Attrs={mod.Attributes}, Runtime={mod.RuntimeVersion}");
    int unresolvedTypes = 0, unresolvedMethods = 0, unresolvedFields = 0, badVtables = 0;
    var stack = new System.Collections.Generic.Stack<TypeDefinition>(mod.Types);
    var allDefs = new System.Collections.Generic.List<TypeDefinition>();
    while (stack.Count > 0)
    {
        var t = stack.Pop();
        allDefs.Add(t);
        foreach (var nt in t.NestedTypes) stack.Push(nt);
    }
    foreach (var t in allDefs)
    {
        if (t.BaseType != null && t.BaseType.Resolve() == null)
        {
            unresolvedTypes++;
            Console.WriteLine($"UNRESOLVED BASE on {t.FullName}: {t.BaseType.FullName}");
        }
        foreach (var ii in t.Interfaces)
        {
            var it = ii.InterfaceType.Resolve();
            if (it == null)
            {
                unresolvedTypes++;
                Console.WriteLine($"UNRESOLVED IFACE on {t.FullName}: {ii.InterfaceType.FullName}");
                continue;
            }
            if (t.Namespace.StartsWith("PvZ_034_Optimizer") && !t.IsAbstract)
            {
                foreach (var im in it.Methods)
                {
                    bool covered = t.Methods.Any(m =>
                        m.Overrides.Any(ov => ov.Name == im.Name && ov.DeclaringType.FullName == ii.InterfaceType.FullName) ||
                        (m.IsVirtual && m.IsPublic && m.Name == im.Name && m.Parameters.Count == im.Parameters.Count));
                    if (!covered)
                    {
                        badVtables++;
                        Console.WriteLine($"UNCOVERED IFACE METHOD on {t.FullName}: {im.FullName}");
                    }
                }
            }
        }
        foreach (var f in t.Fields)
        {
            var ft = f.FieldType;
            while (ft is TypeSpecification ts) ft = ts is GenericInstanceType git ? git.ElementType : ts.ElementType;
            if (ft != null && !(ft is GenericParameter) && ft.Resolve() == null) { unresolvedTypes++; Console.WriteLine($"UNRESOLVED FieldType {t.FullName}::{f.Name}: {ft.FullName}"); }
        }
        foreach (var m in t.Methods)
        {
            foreach (var ov in m.Overrides)
                if (ov.Resolve() == null) { unresolvedMethods++; Console.WriteLine($"UNRESOLVED OVERRIDE {t.FullName}::{m.Name} -> {ov.FullName}"); }
            if (!m.HasBody) continue;
            foreach (var ins in m.Body.Instructions)
            {
                if (ins.Operand is TypeReference tr)
                {
                    var cur = tr;
                    while (cur is TypeSpecification ts) cur = ts is GenericInstanceType git ? git.ElementType : ts.ElementType;
                    if (cur != null && !(cur is GenericParameter) && cur.Resolve() == null)
                    { unresolvedTypes++; Console.WriteLine($"UNRESOLVED TypeRef in {t.FullName}::{m.Name}: {cur.FullName}"); }
                }
                else if (ins.Operand is MethodReference mr && mr.DeclaringType != null && !(mr.DeclaringType is ArrayType))
                {
                    var baseMr = mr is GenericInstanceMethod gim ? gim.ElementMethod : mr;
                    if (baseMr.Resolve() == null)
                    { unresolvedMethods++; Console.WriteLine($"UNRESOLVED MethodRef in {t.FullName}::{m.Name}: {mr.FullName}"); }
                }
                else if (ins.Operand is FieldReference fr && fr.Resolve() == null)
                { unresolvedFields++; Console.WriteLine($"UNRESOLVED FieldRef in {t.FullName}::{m.Name}: {fr.FullName}"); }
            }
        }
    }
    Console.WriteLine($"Cecil Verification: types={allDefs.Count}, unresolvedTypes={unresolvedTypes}, unresolvedMethods={unresolvedMethods}, unresolvedFields={unresolvedFields}, badVtables={badVtables}");
}

using (var cor = AssemblyDefinition.ReadAssembly(Path.Combine(arm64Refs, "System.Private.CoreLib.dll")))
using (var rt = AssemblyDefinition.ReadAssembly(Path.Combine(arm64Refs, "System.Runtime.dll")))
{
    var gcCor = cor.MainModule.Types.FirstOrDefault(x => x.FullName == "System.GC");
    Console.WriteLine("CoreLib System.GC methods: " + (gcCor == null ? "NULL" : string.Join(", ", gcCor.Methods.Select(m => m.FullName))));
    var gcFwd = rt.MainModule.ExportedTypes.FirstOrDefault(x => x.FullName == "System.GC");
    Console.WriteLine("Runtime System.GC forwarder: " + (gcFwd == null ? "NULL" : gcFwd.Scope?.Name));
}

// Compare native ResourceManager async state machine vs cloned StartupOptimizer state machine inside APK's PlantsVsZombies.dll
string apkPath = @"C:\Users\Администратор\Desktop\Новая папка (2)\RU_0.34_work\PvZHybridRemake_Android_0.34_RU_@ModsForPvZ.APK";
using (var zip = System.IO.Compression.ZipFile.OpenRead(apkPath))
{
    var ent = zip.GetEntry("assets/.godot/mono/publish/arm64/PlantsVsZombies.dll")!;
    using var ms = new MemoryStream();
    using (var s = ent.Open()) s.CopyTo(ms);
    ms.Position = 0;
    using var apkAsm = AssemblyDefinition.ReadAssembly(ms, new ReaderParameters { AssemblyResolver = cecilRes });
    void DetailSM(string label, TypeDefinition? td)
    {
        Console.WriteLine($"=== DETAIL {label} ===");
        if (td == null) { Console.WriteLine("NULL"); return; }
        Console.WriteLine($"FullName={td.FullName} Attrs={td.Attributes} HasLayout={td.HasLayoutInfo} Pack={td.PackingSize} Size={td.ClassSize}");
        Console.WriteLine($"Base={td.BaseType?.FullName} (Scope={td.BaseType?.Scope?.Name}, Token={td.BaseType?.MetadataToken})");
        foreach (var ii in td.Interfaces)
            Console.WriteLine($"Iface={ii.InterfaceType.FullName} (Scope={ii.InterfaceType.Scope?.Name}, Token={ii.InterfaceType.MetadataToken})");
        foreach (var ca in td.CustomAttributes)
            Console.WriteLine($"Attr={ca.AttributeType.FullName}");
        foreach (var f in td.Fields)
            Console.WriteLine($"Field={f.Name} Type={f.FieldType.FullName} (Scope={f.FieldType.Scope?.Name}) Attrs={f.Attributes}");
        foreach (var m in td.Methods)
        {
            Console.WriteLine($"Method={m.Name} Attrs={m.Attributes} Impl={m.ImplAttributes} Ret={m.ReturnType.FullName} CallConv={m.CallingConvention}");
            foreach (var ov in m.Overrides)
                Console.WriteLine($"  Override: {ov.FullName} DeclScope={ov.DeclaringType?.Scope?.Name} HasThis={ov.HasThis} ExplicitThis={ov.ExplicitThis} Token={ov.MetadataToken}");
        }
    }
    var rm = apkAsm.MainModule.Types.First(t => t.FullName == "ResourceManager");
    var rmSm = rm.NestedTypes.FirstOrDefault(nt => nt.Name.Contains("LoadFullGameplayResourcesAsync"));
    DetailSM("Native ResourceManager SM in APK", rmSm);
    var opt = apkAsm.MainModule.Types.First(t => t.FullName == "PvZ_034_Optimizer.StartupOptimizer");
    foreach (var nt in opt.NestedTypes)
        DetailSM("Cloned StartupOptimizer Nested in APK: " + nt.Name, nt);
    var not = apkAsm.MainModule.Types.First(t => t.FullName == "PvZ_034_Optimizer.StartupNoticeManager");
    foreach (var nt in not.NestedTypes)
        DetailSM("Cloned StartupNoticeManager Nested in APK: " + nt.Name, nt);

    // Check MethodImpl table sorting in System.Reflection.Metadata
    ms.Position = 0;
    using var pe = new PEReader(ms);
    var md = SRM.PEReaderExtensions.GetMetadataReader(pe);
    Console.WriteLine($"MethodImpl count={md.GetTableRowCount(TableIndex.MethodImpl)}, InterfaceImpl count={md.GetTableRowCount(TableIndex.InterfaceImpl)}");
    uint prevClass = 0;
    int unsortedMethodImpl = 0;
    for (int row = 1; row <= md.GetTableRowCount(TableIndex.MethodImpl); row++)
    {
        var h = MetadataTokens.MethodImplementationHandle(row);
        var mi = md.GetMethodImplementation(h);
        uint cls = (uint)MetadataTokens.GetRowNumber(mi.Type);
        if (cls < prevClass) unsortedMethodImpl++;
        prevClass = cls;
    }
    Console.WriteLine($"Unsorted MethodImpl rows: {unsortedMethodImpl}");
    int compilerGenInOpt = opt.NestedTypes.Concat(not.NestedTypes).Count(nt => nt.Name.Contains('<'));
    Console.WriteLine($"Compiler-generated nested types in PvZ_034_Optimizer: {compilerGenInOpt}");
    using var gs = AssemblyDefinition.ReadAssembly(Path.Combine(arm64Refs, "GodotSharp.dll"));
    var st = gs.MainModule.Types.First(x => x.FullName == "Godot.SceneTree");
    Console.WriteLine("SceneTree events: " + string.Join(", ", st.Events.Select(e => e.Name + ":" + e.EventType.FullName)));
    var sa = gs.MainModule.Types.First(x => x.FullName == "Godot.SignalAwaiter");
    Console.WriteLine($"Godot.SignalAwaiter IsValueType={sa.IsValueType} Base={sa.BaseType?.FullName}");

    Console.WriteLine("=== GodotPlugins types in APK PlantsVsZombies.dll ===");
    foreach (var t in apkAsm.MainModule.Types.Where(t => t.FullName.Contains("GodotPlugins") || t.FullName == "LoadingDefaultView"))
    {
        Console.WriteLine($"Type: {t.FullName} methods={string.Join(", ", t.Methods.Select(m => m.Name))}");
    }
}
