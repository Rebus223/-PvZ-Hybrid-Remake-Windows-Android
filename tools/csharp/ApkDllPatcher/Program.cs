using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using ICSharpCode.Decompiler;
using ICSharpCode.Decompiler.CSharp;
using ICSharpCode.Decompiler.TypeSystem;
using Mono.Cecil;
using Mono.Cecil.Cil;

const string Root = @"C:\Users\Администратор\.gemini\antigravity\brain\fe138566-ec40-4ea7-a7de-29e6f4fe24c0\scratch\android_port";
string pcOrigDll = @"C:\Users\Администратор\Desktop\Новая папка (2)\RU_0.34_work\game_0.34\植物大战僵尸杂交重制版\data_PlantsVsZombies_windows_x86_64\PlantsVsZombies.dll";
string pcRuDll   = @"C:\Users\Администратор\Desktop\Новая папка (2)\RU_0.34_work\game_0.34_RU\data_PlantsVsZombies_windows_x86_64\PlantsVsZombies.dll";
string refDir = Path.Combine(Root, "arm64_refs");
string apkOrigDll = Path.Combine(refDir, "PlantsVsZombies.dll");
string preppedDll = Path.Combine(Root, "apk_PvZ_prepped.dll");
string optDll = Path.Combine(Root, "OptimizerAndroid", "bin", "Release", "net9.0", "PvZ_034_Optimizer.dll");
string patchedDll = Path.Combine(Root, "apk_PvZ_patched.dll");
string extraJson = Path.Combine(Root, "extra_android_cjk.json");

var resolver = new DefaultAssemblyResolver();
resolver.AddSearchDirectory(refDir);
resolver.AddSearchDirectory(Root);

string mode = args.Length > 0 ? args[0] : "--patch";

static string SanitizeTofu(string s)
{
    if (string.IsNullOrEmpty(s)) return s;
    // Skip regex patterns or non-UI tokens
    if (s.StartsWith("^(") && s.Contains("Outer")) return s;
    return s
        .Replace("\u2014", "-")
        .Replace("\u2013", "-")
        .Replace("\u00AB", "\"")
        .Replace("\u00BB", "\"")
        .Replace("\u201C", "\"")
        .Replace("\u201D", "\"")
        .Replace("\u201E", "\"")
        .Replace("\u300C", "\"")
        .Replace("\u300D", "\"")
        .Replace("\u2018", "'")
        .Replace("\u2019", "'")
        .Replace("\u2026", "...")
        .Replace("\u2022", "*")
        .Replace("\u00B7", "-")
        .Replace("\u2550", "=")
        .Replace("\u2116", "#")
        .Replace("\u2192", "->")
        .Replace("\uFF01", "!")
        .Replace("\uFF1A", ":")
        .Replace("\uFF0C", ", ")
        .Replace("\uFF08", "(")
        .Replace("\uFF09", ")")
        .Replace("\uFF1E", ">")
        .Replace("\u2460", "(1)")
        .Replace("\u2461", "(2)")
        .Replace("\u2462", "(3)")
        .Replace("\u2463", "(4)")
        .Replace("\u2464", "(5)")
        .Replace("\u2465", "(6)")
        .Replace("\u200B", "");
}

if (mode == "--dump-type")
{
    var d = new CSharpDecompiler(patchedDll, new DecompilerSettings { ThrowOnAssemblyResolveErrors = false });
    foreach (var tn in args.Skip(1))
        Console.WriteLine(d.DecompileTypeAsString(new FullTypeName(tn)));
    return;
}

if (mode == "--prep-pc")
{
    string pcDir = Path.GetDirectoryName(pcRuDll)!;
    var pcRes = new DefaultAssemblyResolver();
    pcRes.AddSearchDirectory(pcDir);
    using var asm = AssemblyDefinition.ReadAssembly(pcRuDll, new ReaderParameters { AssemblyResolver = pcRes });
    var targetTypes = new HashSet<string>
    {
        "ResourceManager", "LoadingDefaultView", "MainMenu", "DialogBoxTips", "MainButton",
        "StartupLoadDiagnostics", "ProjectResourceUidCache", "FullGameplayResourceManifest",
        "FullGameplayResourceManifestData", "AdobeAnimateGlobalAtlasCache", "TowerDefensePacketBankData",
        "GameplayResourceLoadState", "FullGameplayRootLoadMetric"
    };
    foreach (var t in asm.MainModule.Types)
    {
        if (!targetTypes.Contains(t.FullName)) continue;
        if (!t.IsPublic) { t.IsNotPublic = false; t.IsPublic = true; }
        foreach (var f in t.Fields)
            if (!f.IsPublic) { f.IsPrivate = false; f.IsFamily = false; f.IsAssembly = false; f.IsPublic = true; }
        foreach (var m in t.Methods)
            if (!m.IsPublic && !m.IsVirtual) { m.IsPrivate = false; m.IsFamily = false; m.IsAssembly = false; m.IsPublic = true; }
    }
    asm.Write(Path.Combine(Root, "pc_PvZ_prepped.dll"));
    Console.WriteLine("Wrote pc_PvZ_prepped.dll");
    return;
}

if (mode == "--patch-pc")
{
    string pcDir = Path.GetDirectoryName(pcRuDll)!;
    var pcRes = new DefaultAssemblyResolver();
    pcRes.AddSearchDirectory(pcDir);
    var extraDocPc = JsonDocument.Parse(File.ReadAllText(extraJson));
    var extraMapPc = new Dictionary<string, string>(StringComparer.Ordinal);
    foreach (var prop in extraDocPc.RootElement.GetProperty("by_old_str").EnumerateObject())
        extraMapPc[prop.Name] = SanitizeTofu(prop.Value.GetString());

    string pcTmp = pcRuDll + ".tmp";
    int cjkFixed = 0, tofuFixed = 0;
    using (var asm = AssemblyDefinition.ReadAssembly(pcRuDll, new ReaderParameters { AssemblyResolver = pcRes }))
    {
        var st = new Stack<TypeDefinition>(asm.MainModule.Types);
        while (st.Count > 0)
        {
            var t = st.Pop();
            foreach (var nt in t.NestedTypes) st.Push(nt);
            foreach (var m in t.Methods)
            {
                if (!m.HasBody) continue;
                foreach (var i in m.Body.Instructions)
                {
                    if (i.OpCode == OpCodes.Ldstr && i.Operand is string cur)
                    {
                        string next = cur;
                        if (extraMapPc.TryGetValue(cur, out var ru))
                        {
                            next = ru;
                            cjkFixed++;
                        }
                        string cleaned = SanitizeTofu(next);
                        if (cleaned != next) tofuFixed++;
                        if (cleaned != cur) i.Operand = cleaned;
                    }
                }
            }
        }
        asm.Write(pcTmp);
    }
    File.Move(pcTmp, pcRuDll, overwrite: true);
    Console.WriteLine($"Patched PC PlantsVsZombies.dll: extraCjkFixed={cjkFixed}, tofuCleaned={tofuFixed}");
    return;
}

if (mode == "--prep")
{
    using var asm = AssemblyDefinition.ReadAssembly(apkOrigDll, new ReaderParameters { AssemblyResolver = resolver });
    var targetTypes = new HashSet<string>
    {
        "ResourceManager", "LoadingDefaultView", "MainMenu", "DialogBoxTips", "MainButton",
        "StartupLoadDiagnostics", "ProjectResourceUidCache", "FullGameplayResourceManifest",
        "FullGameplayResourceManifestData", "AdobeAnimateGlobalAtlasCache", "TowerDefensePacketBankData",
        "GameplayResourceLoadState", "FullGameplayRootLoadMetric"
    };
    foreach (var t in asm.MainModule.Types)
    {
        if (!targetTypes.Contains(t.FullName)) continue;
        if (!t.IsPublic) { t.IsNotPublic = false; t.IsPublic = true; }
        foreach (var f in t.Fields)
            if (!f.IsPublic) { f.IsPrivate = false; f.IsFamily = false; f.IsAssembly = false; f.IsPublic = true; }
        foreach (var m in t.Methods)
            if (!m.IsPublic && !m.IsVirtual) { m.IsPrivate = false; m.IsFamily = false; m.IsAssembly = false; m.IsPublic = true; }
        foreach (var nt in t.NestedTypes)
        {
            if (!nt.IsNestedPublic) { nt.IsNestedPrivate = false; nt.IsNestedAssembly = false; nt.IsNestedFamily = false; nt.IsNestedPublic = true; }
            foreach (var f in nt.Fields)
                if (!f.IsPublic) { f.IsPrivate = false; f.IsFamily = false; f.IsAssembly = false; f.IsPublic = true; }
            foreach (var m in nt.Methods)
                if (!m.IsPublic && !m.IsVirtual) { m.IsPrivate = false; m.IsFamily = false; m.IsAssembly = false; m.IsPublic = true; }
        }
    }
    asm.Write(preppedDll);
    Console.WriteLine("Wrote prepped DLL: " + preppedDll);
    return;
}

if (!File.Exists(preppedDll) || !File.Exists(optDll))
    throw new FileNotFoundException($"Missing prepped or optimizer DLL: {preppedDll}, {optDll}");

using var targetAsm = AssemblyDefinition.ReadAssembly(preppedDll, new ReaderParameters { AssemblyResolver = resolver });
using var srcAsm = AssemblyDefinition.ReadAssembly(optDll, new ReaderParameters { AssemblyResolver = resolver });
var tMod = targetAsm.MainModule;
var sMod = srcAsm.MainModule;

// 1. Deep-clone types from PvZ_034_Optimizer.dll directly into PlantsVsZombies.dll!
var cloner = new AssemblyTypeCloner(sMod, tMod);
cloner.CloneAll();
Console.WriteLine($"Embedded {cloner.ClonedTypes.Count} types from PvZ_034_Optimizer directly into PlantsVsZombies.dll");

// 2. Apply all PC ldstr translations directly from PC orig vs PC RU + extra Android/gameplay CJK translations
static IEnumerable<TypeDefinition> AllTypes(ModuleDefinition mod)
{
    var stack = new Stack<TypeDefinition>(mod.Types);
    while (stack.Count > 0)
    {
        var t = stack.Pop();
        yield return t;
        foreach (var nt in t.NestedTypes) stack.Push(nt);
    }
}

var perMethodChanges = new Dictionary<string, List<(int idx, string s0, string s1)>>();
using (var aPcOrig = AssemblyDefinition.ReadAssembly(pcOrigDll))
using (var aPcRu   = AssemblyDefinition.ReadAssembly(pcRuDll))
{
    var mOrigMap = new Dictionary<string, MethodDefinition>();
    foreach (var t in AllTypes(aPcOrig.MainModule))
        foreach (var m in t.Methods)
            if (m.HasBody)
                mOrigMap[t.FullName + "::" + m.Name + "(" + string.Join(",", m.Parameters.Select(p => p.ParameterType.FullName)) + ")"] = m;

    foreach (var t in AllTypes(aPcRu.MainModule))
    {
        foreach (var mr in t.Methods)
        {
            if (!mr.HasBody) continue;
            var key = t.FullName + "::" + mr.Name + "(" + string.Join(",", mr.Parameters.Select(p => p.ParameterType.FullName)) + ")";
            if (!mOrigMap.TryGetValue(key, out var mo)) continue;
            var io = mo.Body.Instructions;
            var ir = mr.Body.Instructions;
            if (io.Count != ir.Count) continue; // structural methods handled separately
            List<(int, string, string)> pairs = null;
            for (int i = 0; i < io.Count; i++)
            {
                if (io[i].OpCode == OpCodes.Ldstr && ir[i].OpCode == OpCodes.Ldstr)
                {
                    var s0 = (string)io[i].Operand;
                    var s1 = (string)ir[i].Operand;
                    if (s0 != s1)
                    {
                        pairs ??= new List<(int, string, string)>();
                        pairs.Add((i, s0, s1));
                    }
                }
            }
            if (pairs != null) perMethodChanges[key] = pairs;
        }
    }
}

var extraDoc = JsonDocument.Parse(File.ReadAllText(extraJson));
var extraMap = new Dictionary<string, string>(StringComparer.Ordinal);
foreach (var prop in extraDoc.RootElement.GetProperty("by_old_str").EnumerateObject())
    extraMap[prop.Name] = prop.Value.GetString();

int replacedPc = 0;
int replacedFallback = 0;
int replacedExtra = 0;

foreach (var t in AllTypes(tMod))
{
    if (t.Namespace == "PvZ_034_Optimizer") continue;
    foreach (var m in t.Methods)
    {
        if (!m.HasBody) continue;
        var mkey = t.FullName + "::" + m.Name + "(" + string.Join(",", m.Parameters.Select(p => p.ParameterType.FullName)) + ")";
        var ins = m.Body.Instructions;

        if (perMethodChanges.TryGetValue(mkey, out var list))
        {
            foreach (var (idx, s0, s1) in list)
            {
                if (idx < ins.Count && ins[idx].OpCode == OpCodes.Ldstr && (string)ins[idx].Operand == s0)
                {
                    ins[idx].Operand = s1;
                    replacedPc++;
                }
                else
                {
                    // Fallback: match exact s0 within this method
                    bool hit = false;
                    foreach (var i in ins)
                    {
                        if (i.OpCode == OpCodes.Ldstr && (string)i.Operand == s0)
                        {
                            i.Operand = s1;
                            replacedFallback++;
                            hit = true;
                        }
                    }
                    if (!hit) Console.WriteLine($"WARNING missed ldstr in {mkey} [{idx}]: {s0}");
                }
            }
        }

        // Extra gameplay/Android strings + SanitizeTofu across all ldstr
        foreach (var i in ins)
        {
            if (i.OpCode == OpCodes.Ldstr && i.Operand is string cur)
            {
                string next = cur;
                if (extraMap.TryGetValue(cur, out var ru))
                {
                    next = ru;
                    replacedExtra++;
                }
                string cleaned = SanitizeTofu(next);
                if (cleaned != cur)
                    i.Operand = cleaned;
            }
        }
    }
}
Console.WriteLine($"ldstr replacements: exactIdx={replacedPc}, fallback={replacedFallback}, extraAndroid={replacedExtra}");

// 3. Apply the 13 structural hooks pointing to our embedded PvZ_034_Optimizer classes!
MethodDefinition FindMethod(string typeFull, string name, int paramCount = -1)
{
    var td = AllTypes(tMod).First(x => x.FullName == typeFull);
    return td.Methods.First(x => x.Name == name && (paramCount < 0 || x.Parameters.Count == paramCount));
}

var optType = AllTypes(tMod).First(x => x.FullName == "PvZ_034_Optimizer.StartupOptimizer");
var noticeType = AllTypes(tMod).First(x => x.FullName == "PvZ_034_Optimizer.StartupNoticeManager");

MethodDefinition OptMethod(string name) => optType.Methods.First(x => x.Name == name);
MethodDefinition NoticeMethod(string name) => noticeType.Methods.First(x => x.Name == name);

void PrependTranslateArg1(MethodDefinition m)
{
    var il = m.Body.GetILProcessor();
    var first = m.Body.Instructions[0];
    il.InsertBefore(first, il.Create(OpCodes.Ldarg_1));
    il.InsertBefore(first, il.Create(OpCodes.Call, OptMethod("TranslateRuntimeText")));
    il.InsertBefore(first, il.Create(OpCodes.Starg_S, m.Parameters[0]));
}

void PrependTranslateTextField(string typeName, string methodName)
{
    var td = AllTypes(tMod).First(x => x.FullName == typeName);
    var m = td.Methods.First(x => x.Name == methodName);
    // Find 'text' field on DialogBoxBase (base type)
    FieldReference textField = null;
    var cur = td;
    while (cur != null && textField == null)
    {
        textField = cur.Fields.FirstOrDefault(f => f.Name == "text");
        if (textField == null && cur.BaseType is TypeReference bt)
            cur = bt.Resolve();
        else break;
    }
    if (textField == null) throw new Exception("Cannot find DialogBoxBase.text for " + typeName);
    var il = m.Body.GetILProcessor();
    var first = m.Body.Instructions[0];
    il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
    il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
    il.InsertBefore(first, il.Create(OpCodes.Ldfld, tMod.ImportReference(textField)));
    il.InsertBefore(first, il.Create(OpCodes.Call, OptMethod("TranslateRuntimeText")));
    il.InsertBefore(first, il.Create(OpCodes.Stfld, tMod.ImportReference(textField)));
}

void PrependNoticeCall(MethodDefinition m)
{
    var il = m.Body.GetILProcessor();
    var first = m.Body.Instructions[0];
    il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
    il.InsertBefore(first, il.Create(OpCodes.Call, NoticeMethod("TryShowStartupNotice")));
}

void ReplaceWithStaticForward1(MethodDefinition m, MethodDefinition target)
{
    m.Body.ExceptionHandlers.Clear();
    m.Body.Variables.Clear();
    m.Body.InitLocals = false;
    var il = m.Body.GetILProcessor();
    m.Body.Instructions.Clear();
    il.Append(il.Create(OpCodes.Ldarg_0));
    il.Append(il.Create(OpCodes.Call, target));
    il.Append(il.Create(OpCodes.Ret));
}

void ReplaceWithStaticForward2(MethodDefinition m, MethodDefinition target)
{
    m.Body.ExceptionHandlers.Clear();
    m.Body.Variables.Clear();
    m.Body.InitLocals = false;
    var il = m.Body.GetILProcessor();
    m.Body.Instructions.Clear();
    il.Append(il.Create(OpCodes.Ldarg_0));
    il.Append(il.Create(OpCodes.Ldarg_1));
    il.Append(il.Create(OpCodes.Call, target));
    il.Append(il.Create(OpCodes.Ret));
}

// 1-5: Runtime text translation
PrependTranslateArg1(FindMethod("BroadCastManager", "BroadCastFloatCreate", 2));
PrependTranslateTextField("DialogBoxChoose", "_PhysicsProcess");
PrependTranslateTextField("DialogBoxTips", "_PhysicsProcess");
PrependTranslateArg1(FindMethod("DialogBoxUser", "OnGetSharedLevelFailed", 1));
PrependTranslateArg1(FindMethod("DialogBoxUser", "OnShareLevelFailed", 1));

// 6: Disable InternetServerManager::CheckStartupVersion
{
    var m = FindMethod("InternetServerManager", "CheckStartupVersion", 0);
    m.Body.ExceptionHandlers.Clear();
    m.Body.Variables.Clear();
    m.Body.InitLocals = false;
    m.Body.Instructions.Clear();
    m.Body.Instructions.Add(Instruction.Create(OpCodes.Ret));
}

// 7: LoadingDefaultView::_Process(double)
ReplaceWithStaticForward2(FindMethod("LoadingDefaultView", "_Process", 1), OptMethod("ProcessLoadingViewFast"));

// 8-9: MainMenu notice hooks
PrependNoticeCall(FindMethod("MainMenu", "_PhysicsProcess", 1));
PrependNoticeCall(FindMethod("MainMenu", "AnimeFinish", 1));

// 10-13: ResourceManager fast loading hooks
{
    var rmReady = FindMethod("ResourceManager", "_Ready", 0);
    var il = rmReady.Body.GetILProcessor();
    var first = rmReady.Body.Instructions[0];
    il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
    il.InsertBefore(first, il.Create(OpCodes.Call, OptMethod("OnResourceManagerReady")));
}
ReplaceWithStaticForward1(FindMethod("ResourceManager", "BeginGameplayAtlasPreload", 0), OptMethod("BeginGameplayAtlasPreloadFast"));
ReplaceWithStaticForward1(FindMethod("ResourceManager", "LoadFullGameplayResourcesAsync", 0), OptMethod("LoadFullGameplayResourcesFastAsync"));
ReplaceWithStaticForward1(FindMethod("ResourceManager", "PumpGameplayAtlasPreload", 0), OptMethod("PumpGameplayAtlasPreloadFast"));

// Verify cloned method Overrides match OptimizerAndroid source before writing
{
    int checkedOverrides = 0;
    foreach (var st in AllTypes(sMod))
    {
        if (!st.FullName.StartsWith("PvZ_034_Optimizer.")) continue;
        var dt = AllTypes(tMod).FirstOrDefault(x => x.FullName == st.FullName)
            ?? throw new InvalidOperationException($"Missing cloned type {st.FullName}");
        foreach (var sm in st.Methods)
        {
            if (sm.Overrides.Count == 0) continue;
            var dm = dt.Methods.FirstOrDefault(x => x.Name == sm.Name && x.Parameters.Count == sm.Parameters.Count)
                ?? throw new InvalidOperationException($"Missing cloned method {st.FullName}::{sm.Name}");
            if (dm.Overrides.Count != sm.Overrides.Count)
                throw new InvalidOperationException($"Override count mismatch on {st.FullName}::{sm.Name}: src={sm.Overrides.Count}, dst={dm.Overrides.Count}");
            checkedOverrides += dm.Overrides.Count;
        }
    }
    Console.WriteLine($"Verified cloned method Overrides: {checkedOverrides}");
}

targetAsm.Write(patchedDll);
Console.WriteLine("Successfully wrote patched Android DLL: " + patchedDll);

// 4. Verify patched DLL cleanly via ICSharpCode.Decompiler
var dec = new CSharpDecompiler(patchedDll, new DecompilerSettings { ThrowOnAssemblyResolveErrors = false });
foreach (var checkType in new[] { "PvZ_034_Optimizer.StartupOptimizer", "PvZ_034_Optimizer.StartupNoticeManager", "MainMenu", "ResourceManager", "LoadingDefaultView", "BroadCastManager", "DialogBoxUser", "InternetServerManager" })
{
    var code = dec.DecompileTypeAsString(new FullTypeName(checkType));
    Console.WriteLine($"Decompile check {checkType}: {code.Length} chars");
}

// Sanity check remaining non-ModEditor gameplay CJK
int remNonMod = 0;
foreach (var t in AllTypes(tMod))
{
    if (t.FullName.Contains("ModEditor") || t.FullName.Contains("XW") || t.FullName.Contains("AdobeAnimate") || t.FullName.Contains("StateMachine")) continue;
    foreach (var m in t.Methods)
    {
        if (!m.HasBody) continue;
        foreach (var ins in m.Body.Instructions)
            if (ins.OpCode == OpCodes.Ldstr && ins.Operand is string s && Regex.IsMatch(s, @"[\u4e00-\u9fff]"))
                remNonMod++;
    }
}
Console.WriteLine($"Remaining CJK ldstr in patched APK DLL (non-ModEditor/internal): {remNonMod}");


sealed class AssemblyTypeCloner
{
    private readonly ModuleDefinition _src;
    private readonly ModuleDefinition _dst;
    private readonly Dictionary<TypeDefinition, TypeDefinition> _typeMap = new();
    private readonly Dictionary<FieldDefinition, FieldDefinition> _fieldMap = new();
    private readonly Dictionary<MethodDefinition, MethodDefinition> _methodMap = new();
    private readonly Dictionary<GenericParameter, GenericParameter> _gpMap = new();

    public List<TypeDefinition> ClonedTypes { get; } = new();

    public AssemblyTypeCloner(ModuleDefinition src, ModuleDefinition dst)
    {
        _src = src;
        _dst = dst;
    }

    public void CloneAll()
    {
        // Pass 1: Create all TypeDefinitions + nested skeletons + generic params
        foreach (var t in _src.Types)
        {
            if (t.Name == "<Module>" || t.Name == "IgnoresAccessChecksToAttribute") continue;
            var nt = CreateTypeSkeleton(t, null);
            _dst.Types.Add(nt);
            ClonedTypes.Add(nt);
        }

        // Pass 2: Fields, properties, events, method signatures + BaseType/Interfaces
        foreach (var kv in _typeMap)
        {
            var st = kv.Key;
            var dt = kv.Value;
            dt.BaseType = MapType(st.BaseType);
            foreach (var iface in st.Interfaces)
            {
                var niface = new InterfaceImplementation(MapType(iface.InterfaceType));
                dt.Interfaces.Add(niface);
            }
            foreach (var f in st.Fields)
            {
                var nf = new FieldDefinition(f.Name, f.Attributes, MapType(f.FieldType));
                if (f.HasConstant) nf.Constant = f.Constant;
                if (f.InitialValue != null && f.InitialValue.Length > 0) nf.InitialValue = f.InitialValue;
                dt.Fields.Add(nf);
                _fieldMap[f] = nf;
            }
            foreach (var m in st.Methods)
            {
                var nm = new MethodDefinition(m.Name, m.Attributes, MapType(m.ReturnType));
                nm.ImplAttributes = m.ImplAttributes;
                nm.CallingConvention = m.CallingConvention;
                nm.SemanticsAttributes = m.SemanticsAttributes;
                foreach (var gp in m.GenericParameters)
                {
                    var ngp = new GenericParameter(gp.Name, nm) { Attributes = gp.Attributes };
                    nm.GenericParameters.Add(ngp);
                    _gpMap[gp] = ngp;
                }
                nm.ReturnType = MapType(m.ReturnType);
                foreach (var p in m.Parameters)
                {
                    var np = new ParameterDefinition(p.Name, p.Attributes, MapType(p.ParameterType));
                    if (p.HasConstant) np.Constant = p.Constant;
                    nm.Parameters.Add(np);
                }
                dt.Methods.Add(nm);
                _methodMap[m] = nm;
            }
            foreach (var prop in st.Properties)
            {
                var nprop = new PropertyDefinition(prop.Name, prop.Attributes, MapType(prop.PropertyType))
                {
                    GetMethod = prop.GetMethod != null && _methodMap.TryGetValue(prop.GetMethod, out var gm) ? gm : null,
                    SetMethod = prop.SetMethod != null && _methodMap.TryGetValue(prop.SetMethod, out var sm) ? sm : null
                };
                if (prop.HasConstant) nprop.Constant = prop.Constant;
                dt.Properties.Add(nprop);
            }
            foreach (var ev in st.Events)
            {
                var nev = new EventDefinition(ev.Name, ev.Attributes, MapType(ev.EventType))
                {
                    AddMethod = ev.AddMethod != null && _methodMap.TryGetValue(ev.AddMethod, out var am) ? am : null,
                    RemoveMethod = ev.RemoveMethod != null && _methodMap.TryGetValue(ev.RemoveMethod, out var rm) ? rm : null,
                    InvokeMethod = ev.InvokeMethod != null && _methodMap.TryGetValue(ev.InvokeMethod, out var im) ? im : null
                };
                dt.Events.Add(nev);
            }
        }

        // Pass 3: Constraints, Method Overrides, Custom attributes + Method bodies
        foreach (var kv in _typeMap)
        {
            CloneAttributes(kv.Key.CustomAttributes, kv.Value.CustomAttributes);
            for (int ii = 0; ii < kv.Key.Interfaces.Count; ii++)
                CloneAttributes(kv.Key.Interfaces[ii].CustomAttributes, kv.Value.Interfaces[ii].CustomAttributes);
            foreach (var gp in kv.Key.GenericParameters)
            {
                var ngp = _gpMap[gp];
                foreach (var c in gp.Constraints)
                    ngp.Constraints.Add(new GenericParameterConstraint(MapType(c.ConstraintType)));
                CloneAttributes(gp.CustomAttributes, ngp.CustomAttributes);
            }
            foreach (var f in kv.Key.Fields)
                CloneAttributes(f.CustomAttributes, _fieldMap[f].CustomAttributes);
            foreach (var m in kv.Key.Methods)
            {
                var nm = _methodMap[m];
                foreach (var ov in m.Overrides)
                    nm.Overrides.Add(MapMethod(ov));
                foreach (var gp in m.GenericParameters)
                {
                    var ngp = _gpMap[gp];
                    foreach (var c in gp.Constraints)
                        ngp.Constraints.Add(new GenericParameterConstraint(MapType(c.ConstraintType)));
                    CloneAttributes(gp.CustomAttributes, ngp.CustomAttributes);
                }
                for (int pi = 0; pi < m.Parameters.Count; pi++)
                    CloneAttributes(m.Parameters[pi].CustomAttributes, nm.Parameters[pi].CustomAttributes);
                CloneAttributes(m.MethodReturnType.CustomAttributes, nm.MethodReturnType.CustomAttributes);
                CloneAttributes(m.CustomAttributes, nm.CustomAttributes);
                if (m.HasBody)
                    CloneBody(m.Body, nm.Body);
            }
            for (int pri = 0; pri < kv.Key.Properties.Count; pri++)
                CloneAttributes(kv.Key.Properties[pri].CustomAttributes, kv.Value.Properties[pri].CustomAttributes);
            for (int evi = 0; evi < kv.Key.Events.Count; evi++)
                CloneAttributes(kv.Key.Events[evi].CustomAttributes, kv.Value.Events[evi].CustomAttributes);
        }
    }

    private TypeDefinition CreateTypeSkeleton(TypeDefinition st, TypeDefinition declaring)
    {
        var dt = new TypeDefinition(declaring == null ? st.Namespace : "", st.Name, st.Attributes);
        dt.ClassSize = st.ClassSize;
        dt.PackingSize = st.PackingSize;
        _typeMap[st] = dt;
        foreach (var gp in st.GenericParameters)
        {
            var ngp = new GenericParameter(gp.Name, dt) { Attributes = gp.Attributes };
            dt.GenericParameters.Add(ngp);
            _gpMap[gp] = ngp;
        }
        foreach (var n in st.NestedTypes)
        {
            var cn = CreateTypeSkeleton(n, dt);
            dt.NestedTypes.Add(cn);
        }
        return dt;
    }

    private TypeReference MapType(TypeReference tr)
    {
        if (tr == null) return null;
        if (tr is GenericParameter gp)
            return _gpMap.TryGetValue(gp, out var ngp) ? ngp : tr;
        if (tr is Mono.Cecil.ArrayType at)
            return new Mono.Cecil.ArrayType(MapType(at.ElementType), at.Rank);
        if (tr is Mono.Cecil.ByReferenceType brt)
            return new Mono.Cecil.ByReferenceType(MapType(brt.ElementType));
        if (tr is Mono.Cecil.PointerType pt)
            return new Mono.Cecil.PointerType(MapType(pt.ElementType));
        if (tr is PinnedType pin)
            return new PinnedType(MapType(pin.ElementType));
        if (tr is RequiredModifierType rmt)
            return new RequiredModifierType(MapType(rmt.ModifierType), MapType(rmt.ElementType));
        if (tr is OptionalModifierType omt)
            return new OptionalModifierType(MapType(omt.ModifierType), MapType(omt.ElementType));
        if (tr is GenericInstanceType git)
        {
            var ngit = new GenericInstanceType(MapType(git.ElementType));
            foreach (var a in git.GenericArguments)
                ngit.GenericArguments.Add(MapType(a));
            return _dst.ImportReference(ngit);
        }
        if (tr is TypeDefinition td && _typeMap.TryGetValue(td, out var mappedTd))
            return mappedTd;
        if (tr.Scope is AssemblyNameReference anr && anr.Name == "PlantsVsZombies")
        {
            var localTd = AllDstTypes().FirstOrDefault(x => x.FullName == tr.FullName);
            if (localTd != null) return localTd;
        }
        if (tr.Module == _src && tr.Resolve() is TypeDefinition srcTd && _typeMap.TryGetValue(srcTd, out var localSrcTd))
            return localSrcTd;
        return _dst.ImportReference(tr);
    }

    private IEnumerable<TypeDefinition> AllDstTypes()
    {
        var stack = new Stack<TypeDefinition>(_dst.Types);
        while (stack.Count > 0)
        {
            var t = stack.Pop();
            yield return t;
            foreach (var n in t.NestedTypes) stack.Push(n);
        }
    }

    private FieldReference MapField(FieldReference fr)
    {
        if (fr is FieldDefinition fd && _fieldMap.TryGetValue(fd, out var mapped)) return mapped;
        if (fr.DeclaringType is GenericInstanceType git && git.ElementType.Resolve() is TypeDefinition td && _typeMap.TryGetValue(td, out var dtd))
        {
            var df = dtd.Fields.First(x => x.Name == fr.Name);
            return new FieldReference(df.Name, MapType(fr.FieldType), MapType(git));
        }
        if (fr.DeclaringType.Resolve() is TypeDefinition std && _typeMap.TryGetValue(std, out var dt))
            return dt.Fields.First(x => x.Name == fr.Name);
        if (fr.DeclaringType.Scope is AssemblyNameReference anr && anr.Name == "PlantsVsZombies")
        {
            var localTd = AllDstTypes().First(x => x.FullName == fr.DeclaringType.FullName);
            return localTd.Fields.First(x => x.Name == fr.Name);
        }
        var nfr = new FieldReference(fr.Name, MapType(fr.FieldType), MapType(fr.DeclaringType));
        return _dst.ImportReference(nfr);
    }

    private MethodReference MapMethod(MethodReference mr)
    {
        if (mr is GenericInstanceMethod gim)
        {
            var ngim = new GenericInstanceMethod(MapMethod(gim.ElementMethod));
            foreach (var a in gim.GenericArguments) ngim.GenericArguments.Add(MapType(a));
            return ngim;
        }
        if (mr is MethodDefinition md && _methodMap.TryGetValue(md, out var mapped)) return mapped;
        if (mr.DeclaringType is GenericInstanceType git)
        {
            var resolved = mr.Resolve();
            MethodReference baseRef = mr;
            if (resolved != null && _methodMap.TryGetValue(resolved, out var mdef))
                baseRef = mdef;
            var nmr = new MethodReference(mr.Name, MapType(mr.ReturnType), MapType(git))
            {
                HasThis = mr.HasThis,
                ExplicitThis = mr.ExplicitThis,
                CallingConvention = mr.CallingConvention
            };
            foreach (var p in mr.Parameters)
                nmr.Parameters.Add(new ParameterDefinition(p.Name, p.Attributes, p.ParameterType is GenericParameter ? p.ParameterType : MapType(p.ParameterType)));
            foreach (var gp in mr.GenericParameters)
                nmr.GenericParameters.Add(new GenericParameter(gp.Name, nmr));
            return _dst.ImportReference(nmr);
        }
        if (mr.DeclaringType.Resolve() is TypeDefinition std && _typeMap.TryGetValue(std, out var dt))
        {
            return dt.Methods.First(x => x.Name == mr.Name && x.Parameters.Count == mr.Parameters.Count);
        }
        if (mr.DeclaringType.Scope is AssemblyNameReference anr && anr.Name == "PlantsVsZombies")
        {
            var localTd = AllDstTypes().First(x => x.FullName == mr.DeclaringType.FullName);
            var localMd = localTd.Methods.FirstOrDefault(x => x.Name == mr.Name && x.Parameters.Count == mr.Parameters.Count);
            if (localMd != null) return localMd;
        }
        var resMr = new MethodReference(mr.Name, MapType(mr.ReturnType), MapType(mr.DeclaringType))
        {
            HasThis = mr.HasThis,
            ExplicitThis = mr.ExplicitThis,
            CallingConvention = mr.CallingConvention
        };
        foreach (var gp in mr.GenericParameters)
            resMr.GenericParameters.Add(new GenericParameter(gp.Name, resMr));
        foreach (var p in mr.Parameters)
            resMr.Parameters.Add(new ParameterDefinition(p.Name, p.Attributes, p.ParameterType is GenericParameter ? p.ParameterType : MapType(p.ParameterType)));
        return _dst.ImportReference(resMr);
    }

    private void CloneAttributes(Mono.Collections.Generic.Collection<CustomAttribute> src, Mono.Collections.Generic.Collection<CustomAttribute> dst)
    {
        foreach (var ca in src)
        {
            var nca = new CustomAttribute(MapMethod(ca.Constructor));
            foreach (var arg in ca.ConstructorArguments)
                nca.ConstructorArguments.Add(new CustomAttributeArgument(MapType(arg.Type), arg.Value is TypeReference trv ? MapType(trv) : arg.Value));
            foreach (var fa in ca.Fields)
                nca.Fields.Add(new CustomAttributeNamedArgument(fa.Name, new CustomAttributeArgument(MapType(fa.Argument.Type), fa.Argument.Value)));
            foreach (var pa in ca.Properties)
                nca.Properties.Add(new CustomAttributeNamedArgument(pa.Name, new CustomAttributeArgument(MapType(pa.Argument.Type), pa.Argument.Value)));
            dst.Add(nca);
        }
    }

    private void CloneBody(MethodBody sb, MethodBody db)
    {
        db.InitLocals = sb.InitLocals;
        db.MaxStackSize = sb.MaxStackSize;
        foreach (var v in sb.Variables)
            db.Variables.Add(new VariableDefinition(MapType(v.VariableType)));

        var insMap = new Dictionary<Instruction, Instruction>();
        var list = new List<Instruction>(sb.Instructions.Count);
        foreach (var si in sb.Instructions)
        {
            Instruction di;
            if (si.Operand == null) di = Instruction.Create(si.OpCode);
            else if (si.Operand is Instruction) di = Instruction.Create(si.OpCode, Instruction.Create(OpCodes.Nop));
            else if (si.Operand is Instruction[] arr) di = Instruction.Create(si.OpCode, new Instruction[arr.Length]);
            else if (si.Operand is TypeReference tr) di = Instruction.Create(si.OpCode, MapType(tr));
            else if (si.Operand is MethodReference mr) di = Instruction.Create(si.OpCode, MapMethod(mr));
            else if (si.Operand is FieldReference fr) di = Instruction.Create(si.OpCode, MapField(fr));
            else if (si.Operand is VariableDefinition vd) di = Instruction.Create(si.OpCode, db.Variables[vd.Index]);
            else if (si.Operand is ParameterDefinition pd)
            {
                if (pd.Index < 0) di = Instruction.Create(si.OpCode, db.ThisParameter);
                else di = Instruction.Create(si.OpCode, db.Method.Parameters[pd.Index]);
            }
            else if (si.Operand is string str) di = Instruction.Create(si.OpCode, str);
            else if (si.Operand is sbyte sbv) di = Instruction.Create(si.OpCode, sbv);
            else if (si.Operand is byte bv) di = Instruction.Create(si.OpCode, bv);
            else if (si.Operand is int iv) di = Instruction.Create(si.OpCode, iv);
            else if (si.Operand is long lv) di = Instruction.Create(si.OpCode, lv);
            else if (si.Operand is float fv) di = Instruction.Create(si.OpCode, fv);
            else if (si.Operand is double dv) di = Instruction.Create(si.OpCode, dv);
            else throw new NotSupportedException("Unsupported IL operand: " + si.Operand.GetType().FullName);

            insMap[si] = di;
            list.Add(di);
            db.Instructions.Add(di);
        }

        for (int i = 0; i < sb.Instructions.Count; i++)
        {
            var si = sb.Instructions[i];
            var di = list[i];
            if (si.Operand is Instruction ti) di.Operand = insMap[ti];
            else if (si.Operand is Instruction[] tarr) di.Operand = tarr.Select(x => insMap[x]).ToArray();
        }

        foreach (var eh in sb.ExceptionHandlers)
        {
            var neh = new ExceptionHandler(eh.HandlerType)
            {
                TryStart = eh.TryStart != null ? insMap[eh.TryStart] : null,
                TryEnd = eh.TryEnd != null ? insMap[eh.TryEnd] : null,
                HandlerStart = eh.HandlerStart != null ? insMap[eh.HandlerStart] : null,
                HandlerEnd = eh.HandlerEnd != null ? insMap[eh.HandlerEnd] : null,
                FilterStart = eh.FilterStart != null ? insMap[eh.FilterStart] : null,
                CatchType = eh.CatchType != null ? MapType(eh.CatchType) : null
            };
            db.ExceptionHandlers.Add(neh);
        }
    }
}
