using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 12주차 — 절차적 Shader Graph를 코드로 만든다(11주차 Week11GraphBuilder와 같은 방식 · Shader Graph 내부 API · 리플렉션).
///   ① 1-1 마법진 시작 그래프: 속성 6개 + 회전하는 UV(Time × Speed → Rotate)까지. 학생은 극좌표부터 직접 잇는다
///   ② 마법진 정답 그래프(BuildCircle) — 이 패키지에는 정답 메뉴가 없다. 1-1 시작 그래프가 같은 함수를 쓴다
///   ③ 파티클 재료 그래프 2개(더하기 · 알파) — 텍스처 없이 UV 거리로 동그란 점을 만든다(1단계와 같은 원리)
///   Unity 6.6 · Shader Graph 17.6에서 확인했다.
/// </summary>
public static class Week12GraphBuilder
{
    const BindingFlags ALL = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static Assembly SG => typeof(UnityEditor.ShaderGraph.Internal.ColorShaderProperty).Assembly;
    static Assembly URP => Type.GetType("UnityEditor.Rendering.Universal.ShaderGraph.UniversalTarget, Unity.RenderPipelines.Universal.Editor", true).Assembly;
    static Type T(Assembly a, string n) => a.GetType(n) ?? throw new Exception("타입 없음: " + n);

    static object Call(object o, string m, params object[] args)
    {
        var t = o as Type ?? o.GetType();
        var target = o is Type ? null : o;
        foreach (var mi in t.GetMethods(ALL).Where(x => x.Name == m && x.GetParameters().Length >= args.Length))
        {
            var ps = mi.GetParameters();
            var full = new object[ps.Length];
            bool ok = true;
            for (int i = 0; i < ps.Length; i++)
            {
                if (i < args.Length) { if (args[i] != null && !ps[i].ParameterType.IsInstanceOfType(args[i]) && !ps[i].ParameterType.IsArray) { ok = false; break; } full[i] = args[i]; }
                else if (ps[i].HasDefaultValue) full[i] = ps[i].DefaultValue;
                else { ok = false; break; }
            }
            if (ok) return mi.Invoke(target, full);
        }
        throw new Exception($"메서드 없음: {t.Name}.{m}");
    }

    static object Get(object o, string n)
    {
        var t = o as Type ?? o.GetType(); var target = o is Type ? null : o;
        var p = t.GetProperty(n, ALL); if (p != null) return p.GetValue(target);
        var f = t.GetField(n, ALL); if (f != null) return f.GetValue(target);
        throw new Exception($"멤버 없음: {t.Name}.{n}");
    }

    static void Set(object o, string n, object v)
    {
        var t = o.GetType();
        var p = t.GetProperty(n, ALL); if (p != null && p.CanWrite) { p.SetValue(o, v); return; }
        var f = t.GetField(n, ALL); if (f != null) { f.SetValue(o, v); return; }
        throw new Exception($"쓸 수 없음: {t.Name}.{n}");
    }

    static void SetSlot(object node, int id, object value)
    {
        var ms = T(SG, "UnityEditor.ShaderGraph.MaterialSlot");
        var mi = node.GetType().GetMethods(ALL).First(m => m.Name == "FindSlot" && m.IsGenericMethod).MakeGenericMethod(ms);
        var slot = mi.Invoke(node, new object[] { id });
        slot.GetType().GetProperty("value", ALL).SetValue(slot, value);
    }

    static object New(string shortName) => Activator.CreateInstance(T(SG, "UnityEditor.ShaderGraph.Internal." + shortName), true);
    static object Block(Type owner, string sub, string field) => Get(owner.GetNestedType(sub, ALL), field);

    /// <summary>URP 메뉴 'Sprite Unlit Shader Graph'와 같은 빈 그래프. 조명을 받지 않는다 — 밤 맵에서도 제 색으로 빛난다.</summary>
    static object NewSpriteUnlitGraph(string blend)
    {
        var target = Activator.CreateInstance(T(URP, "UnityEditor.Rendering.Universal.ShaderGraph.UniversalTarget"));
        Call(target, "TrySetActiveSubTarget", T(URP, "UnityEditor.Rendering.Universal.ShaderGraph.UniversalSpriteUnlitSubTarget"));
        var alphaMode = Get(target, "alphaMode").GetType();
        Set(target, "alphaMode", Enum.Parse(alphaMode, blend));
        var bf = T(SG, "UnityEditor.ShaderGraph.BlockFields");
        var descType = T(SG, "UnityEditor.ShaderGraph.BlockFieldDescriptor");
        var list = new List<object>
        {
            Block(bf, "VertexDescription", "Position"), Block(bf, "VertexDescription", "Normal"), Block(bf, "VertexDescription", "Tangent"),
            Block(bf, "SurfaceDescription", "BaseColor"), Block(bf, "SurfaceDescription", "Alpha"),
        };
        var blocks = Array.CreateInstance(descType, list.Count);
        for (int i = 0; i < list.Count; i++) blocks.SetValue(list[i], i);
        var targets = Array.CreateInstance(T(SG, "UnityEditor.ShaderGraph.Target"), 1);
        targets.SetValue(target, 0);

        var graph = Activator.CreateInstance(T(SG, "UnityEditor.ShaderGraph.GraphData"), true);
        Call(graph, "AddContexts");
        Call(graph, "InitializeOutputs", targets, blocks);
        Call(graph, "AddCategory", Call(T(SG, "UnityEditor.ShaderGraph.CategoryData"), "DefaultCategory", new object[] { null }));
        Set(graph, "path", "Shader Graphs");
        return graph;
    }

    static void Place(object node, float x, float y)
    {
        var ds = Get(node, "drawState");
        Set(ds, "position", new Rect(x, y, 0, 0));
        Set(ds, "expanded", true);
        Set(node, "drawState", ds);
    }

    static object AddNode(object graph, string type, float x, float y)
    {
        var n = Activator.CreateInstance(T(SG, "UnityEditor.ShaderGraph." + type), true);
        Place(n, x, y);
        Call(graph, "AddNode", n);
        return n;
    }

    static object AddProperty(object graph, object prop, string display, float x, float y)
    {
        Set(prop, "displayName", display);
        Set(prop, "overrideReferenceName", "_" + display);   // 학생이 이름만 쓰면 자동으로 생기는 Reference와 같다
        Call(graph, "AddGraphInput", prop);
        var node = Activator.CreateInstance(T(SG, "UnityEditor.ShaderGraph.PropertyNode"), true);
        Place(node, x, y);
        Call(graph, "AddNode", node);
        Set(node, "property", prop);
        return node;
    }

    static object Slider(float min, float max, float value)
    {
        var p = New("Vector1ShaderProperty");
        Set(p, "floatType", UnityEditor.ShaderGraph.Internal.FloatType.Slider);
        Set(p, "rangeValues", new Vector2(min, max));
        Set(p, "value", value);
        return p;
    }

    /// <summary>그래프 창의 Float 노드(상수) — Multiply의 B 칸은 행렬 타입이라 값을 직접 넣지 않고 이 노드를 잇는다</summary>
    static object Const(object graph, float v, float x, float y)
    {
        var n = AddNode(graph, "Vector1Node", x, y);
        SetSlot(n, 1, v);
        return n;
    }

    static object Float(float value) { var p = New("Vector1ShaderProperty"); Set(p, "value", value); return p; }

    static object HdrColor(Color c)
    {
        var p = New("ColorShaderProperty"); Set(p, "value", c);
        Set(p, "colorMode", UnityEditor.ShaderGraph.Internal.ColorMode.HDR);
        return p;
    }

    static void Link(object graph, object from, int fromSlot, object to, int toSlot) =>
        Call(graph, "Connect", Call(from, "GetSlotReference", fromSlot), Call(to, "GetSlotReference", toSlot));

    static object BlockNode(object graph, string fieldName)
    {
        var ctx = Get(graph, "fragmentContext");
        foreach (var r in (IEnumerable)Get(ctx, "blocks"))
        {
            var b = Get(r, "value");
            var d = Get(b, "descriptor"); if ((string)Get(d, "tag") + "." + (string)Get(d, "name") == fieldName) return b;
        }
        throw new Exception("블록 없음: " + fieldName);
    }

    static void Write(string path, object graph)
    {
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
        Call(T(SG, "UnityEditor.ShaderGraph.FileUtilities"), "WriteShaderGraphToDisk", path, graph);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
    }

    // ─────────────────────────────────────────────── 마법진

    /// <summary>마법진 권장값 (1-1 · 정답 · 체크포인트 기준)</summary>
    public static readonly Color CIRCLE_COLOR = new Color(0.25f, 0.85f, 1f);   // 청록 · HDR Intensity 1 (13주차 Bloom 때 올린다)
    public const float RING_RADIUS = 0.8f, RING_WIDTH = 0.08f, SPOKES = 8, SPEED = 0.785f, PULSE_SPEED = 3f;

    public enum Stage { Start, Ring, Answer }   // Start = 1-1(학생 출발점) · Ring = 링까지 · Answer = 마디 · 맥동까지

    public class CircleOptions
    {
        public Stage stage = Stage.Answer;
        public bool forgetTimes2Pi = false;    // 함정 실험: 각도 × 6.28을 빼면 Sine 한 주기가 한 바퀴보다 길어진다
        public bool smoothRing = true;         // false면 Step(딱딱한 경계) — Smoothstep 비교용
        public float stepEdge = 0;             // 함정 실험: Step 노드 Edge 기본값 1을 그대로 두면 마디가 거의 사라진다
    }

    public static string BuildCircle(string path, CircleOptions o = null)
    {
        o ??= new CircleOptions();
        var graph = NewSpriteUnlitGraph("Alpha");

        // ── 속성 6개 (1-1이 만들어 준다) ─────────────────────────────
        var color = AddProperty(graph, HdrColor(Week12Common.Hdr(CIRCLE_COLOR, 1)), "Color", -400, -200);
        var radius = AddProperty(graph, Slider(0, 1, RING_RADIUS), "RingRadius", -1300, 80);
        var width = AddProperty(graph, Slider(0.005f, 0.3f, RING_WIDTH), "RingWidth", -1300, 140);
        var spokes = AddProperty(graph, Float(SPOKES), "Spokes", -1900, 260);
        var speed = AddProperty(graph, Float(SPEED), "Speed", -2300, -80);
        var pulse = AddProperty(graph, Float(PULSE_SPEED), "PulseSpeed", -1300, 520);

        // ── 회전하는 UV (1-1이 만들어 준다): Time × Speed(라디안/초) → Rotate(UV 중심 0.5, 0.5) ──
        var time = AddNode(graph, "TimeNode", -2300, 0);
        var spin = AddNode(graph, "MultiplyNode", -2100, -40);
        Link(graph, time, 0, spin, 0); Link(graph, speed, 0, spin, 1);
        var rotate = AddNode(graph, "RotateNode", -1900, -60);
        Link(graph, spin, 2, rotate, 2);

        Link(graph, color, 0, BlockNode(graph, "SurfaceDescription.BaseColor"), 0);
        if (o.stage == Stage.Start) { Write(path, graph); return path; }

        // ── ① 극좌표: Polar Coordinates(UV ← 회전한 UV) → Split. R = 중심에서 거리(가장자리 1) · G = 각도(−0.5~0.5 바퀴 × Length Scale) ──
        var polar = AddNode(graph, "PolarCoordinatesNode", -1650, -60);
        Link(graph, rotate, 3, polar, 0);
        Link(graph, spokes, 0, polar, 3);                       // Length Scale = Spokes → 한 바퀴에 G가 Spokes만큼 변한다
        var split = AddNode(graph, "SplitNode", -1450, -60);
        Link(graph, polar, 4, split, 0);

        // ── ② 링: |R − RingRadius| → Smoothstep(0, RingWidth) → One Minus — 반지름 근처만 1 ──
        var sub = AddNode(graph, "SubtractNode", -1100, 0);
        Link(graph, split, 1, sub, 0); Link(graph, radius, 0, sub, 1);
        var abs = AddNode(graph, "AbsoluteNode", -950, 0);
        Link(graph, sub, 2, abs, 0);
        object ringEdge;
        if (o.smoothRing)
        {
            ringEdge = AddNode(graph, "SmoothstepNode", -800, 0);
            Link(graph, width, 0, ringEdge, 1); Link(graph, abs, 1, ringEdge, 2);   // Edge1 = 0(기본값) · Edge2 = RingWidth
        }
        else
        {
            ringEdge = AddNode(graph, "StepNode", -800, 0);
            Link(graph, width, 0, ringEdge, 0); Link(graph, abs, 1, ringEdge, 1);   // 비교용: 경계가 계단
        }
        var ring = AddNode(graph, "OneMinusNode", -620, 0);
        Link(graph, ringEdge, o.smoothRing ? 3 : 2, ring, 0);

        object pattern = ring; int patternSlot = 1;
        if (o.stage == Stage.Answer)
        {
            // ── ③ 마디: Sine(G × 6.28) → Step(0) → 링 × 마디. 한 바퀴에 Spokes개의 밝은 마디 ──
            var tau = AddNode(graph, "MultiplyNode", -1100, 260);
            Link(graph, split, 2, tau, 0);
            Link(graph, Const(graph, o.forgetTimes2Pi ? 1f : 6.2832f, -1300, 320), 0, tau, 1);
            var sine = AddNode(graph, "SineNode", -950, 260);
            Link(graph, tau, 2, sine, 0);
            var dash = AddNode(graph, "StepNode", -800, 260);
            Link(graph, sine, 1, dash, 1);
            SetSlot(dash, 0, new Vector4(o.stepEdge, o.stepEdge, o.stepEdge, o.stepEdge));   // Edge = 0 → Sine ≥ 0인 절반만 1 (Step의 Edge 기본값은 1이다 — 함정)
            var dashed = AddNode(graph, "MultiplyNode", -450, 120);
            Link(graph, ring, 1, dashed, 0); Link(graph, dash, 2, dashed, 1);

            // ── ④ 맥동: Sine(Time × PulseSpeed) → Remap(−1~1 → 0.4~1) → × 무늬 ──
            var ptime = AddNode(graph, "MultiplyNode", -1100, 480);
            Link(graph, time, 0, ptime, 0); Link(graph, pulse, 0, ptime, 1);
            var psine = AddNode(graph, "SineNode", -950, 480);
            Link(graph, ptime, 2, psine, 0);
            var premap = AddNode(graph, "RemapNode", -800, 480);
            Link(graph, psine, 1, premap, 0);
            SetSlot(premap, 2, new Vector2(0.4f, 1f));          // In Min Max는 기본값 (−1, 1) 그대로 — Sine 범위와 같다
            var lit = AddNode(graph, "MultiplyNode", -300, 200);
            Link(graph, dashed, 2, lit, 0); Link(graph, premap, 3, lit, 1);
            pattern = lit; patternSlot = 2;
        }
        Link(graph, pattern, patternSlot, BlockNode(graph, "SurfaceDescription.Alpha"), 0);
        Write(path, graph);
        return path;
    }

    // ─────────────────────────────────────────────── 파티클 재료

    /// <summary>
    /// 동그란 점: Polar의 R(가장자리 1) → Smoothstep(1, 0) 대신 One Minus(Smoothstep(0, 1, R)) — 가운데 1, 가장자리 0.
    /// 색 = Tint(HDR). 파티클의 Start Color · Color over Lifetime은 정점 색으로 들어와 Sprite 셰이더가 스스로 곱한다.
    /// blend = "Additive"(섬광 · 파편 · 불씨 — 겹칠수록 밝다) 또는 "Alpha"(연기 — 겹쳐도 뒤를 가린다)
    /// </summary>
    public static string BuildFxDot(string path, string blend)
    {
        var graph = NewSpriteUnlitGraph(blend);
        var tint = AddProperty(graph, HdrColor(Color.white), "Tint", -600, -120);
        var polar = AddNode(graph, "PolarCoordinatesNode", -1100, 60);
        var split = AddNode(graph, "SplitNode", -900, 60);
        Link(graph, polar, 4, split, 0);
        var smooth = AddNode(graph, "SmoothstepNode", -700, 60);
        Link(graph, split, 1, smooth, 2);                 // Edge1 0 · Edge2 1(기본값 아님 → 아래에서)
        SetSlot(smooth, 1, new Vector4(1, 1, 1, 1));
        var dot = AddNode(graph, "OneMinusNode", -500, 60);
        Link(graph, smooth, 3, dot, 0);
        // 정점 색(파티클 색)은 Sprite Unlit 패스가 마지막에 스스로 곱한다 — 그래프에서 또 곱하면 색이 제곱된다(테스트에서 확인)
        Link(graph, tint, 0, BlockNode(graph, "SurfaceDescription.BaseColor"), 0);
        Link(graph, dot, 1, BlockNode(graph, "SurfaceDescription.Alpha"), 0);
        Write(path, graph);
        return path;
    }
}
