using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using C = Week12Common;
using G = Week12GraphBuilder;
using Object = UnityEngine.Object;

public static class Week12Lab
{
    [MenuItem(C.MENU + "1-1. 마법진 시작 그래프 만들기 — 속성 6개 · 회전하는 UV", priority = 11)]
    public static void StartGraph() // 12주차 마법진 기본 셰이더 그래프 및 머티리얼 생성
    {
        if (C.Busy("1-1")) return;
        Week12Code.BackupOnce();
        if (File.Exists(C.GRAPH) && !EditorUtility.DisplayDialog("1-1", "SG_MagicCircle이 이미 있습니다.\n처음 상태(속성 6개 · 회전 UV)로 다시 만들까요? 이어 붙인 노드는 지워집니다.", "다시 만들기", "취소")) return;
        G.BuildCircle(C.GRAPH, new G.CircleOptions { stage = G.Stage.Start });
        var mat = AssetDatabase.LoadAssetAtPath<Material>(C.MATERIAL);
        if (mat == null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(C.MATERIAL));
            mat = new Material(AssetDatabase.LoadAssetAtPath<Shader>(C.GRAPH));
            AssetDatabase.CreateAsset(mat, C.MATERIAL);
        }
        else mat.shader = AssetDatabase.LoadAssetAtPath<Shader>(C.GRAPH);
        AssetDatabase.SaveAssets();
        PlaceCircle(mat);
        EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<Object>(C.GRAPH));
        Debug.Log("[실습] 1-1 SG_MagicCircle (Sprite Unlit) · M_MagicCircle · 플레이어 발밑에 'CG2 Magic Circle'\n" +
                  "| 만든 것 | 내용 |\n|---|---|\n" +
                  $"| 속성 6개 | Color (HDR) · RingRadius {G.RING_RADIUS} · RingWidth {G.RING_WIDTH} · Spokes {G.SPOKES} · Speed {G.SPEED} (라디안/초) · PulseSpeed {G.PULSE_SPEED} |\n" +
                  "| 노드 | Time → Multiply(× Speed) → Rotate의 Rotation — 그림이 돌아갈 UV. Rotate의 Out은 아직 아무 데도 안 이었다 |\n" +
                  "| 출력 | Base Color ← Color · Alpha는 비어 있다(1) → 지금은 네모 전체가 칠해진다 |\n" +
                  "        ── 다음 ── (직접) Polar Coordinates · Split · 링 노드 4개 → Alpha → Save Asset → 1-2");
    }

    static void PlaceCircle(Material mat) // 플레이어 하위에 마법진 스프라이트 오브젝트 배치
    {
        var player = GameObject.FindWithTag("Player");
        if (player == null) { Debug.LogWarning("[실습] Player 태그 오브젝트가 없다 — 씬을 확인"); return; }
        var t = player.transform.Find(C.CIRCLE);
        if (t == null)
        {
            var go = new GameObject(C.CIRCLE);
            Undo.RegisterCreatedObjectUndo(go, "Magic Circle");
            t = go.transform; t.SetParent(player.transform, false);
            go.AddComponent<SpriteRenderer>();
        }
        t.localPosition = new Vector3(0, -0.35f, 0);
        t.localScale = Vector3.one * 4f;
        var sr = t.GetComponent<SpriteRenderer>();
        sr.sprite = C.WhiteSprite(); sr.sharedMaterial = mat;
        sr.sortingLayerName = "Ground"; sr.sortingOrder = 100;
        EditorSceneManager_MarkDirty();
    }

    static void EditorSceneManager_MarkDirty() => UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene()); // 현재 씬을 수정됨 상태로 표시

    public struct CircleShot { public float ringR, ringW, coverage; public int dashes; public float maxGray; public Texture2D tex; } // 마법진 렌더링 측정 결과 구조체

    public static CircleShot ShootCircle(Material src, int px = 200, bool still = true) // 마법진 머티리얼을 촬영하여 반지름·두께·마디 수 측정
    {
        var mat = new Material(src) { hideFlags = HideFlags.DontSave };
        if (still) { if (mat.HasProperty("_Speed")) mat.SetFloat("_Speed", 0); if (mat.HasProperty("_PulseSpeed")) mat.SetFloat("_PulseSpeed", 0); }
        var go = new GameObject("CG2 Circle Probe") { hideFlags = HideFlags.DontSave };
        go.transform.position = C.STAGE; go.transform.localScale = Vector3.one * 4;
        var sr = go.AddComponent<SpriteRenderer>(); sr.sprite = C.WhiteSprite(); sr.sharedMaterial = mat; sr.sortingLayerName = "FX";
        var cam = C.Cam(C.STAGE, 2f);
        var t = C.Shoot(cam, px, px);
        Object.DestroyImmediate(cam.gameObject); Object.DestroyImmediate(go); Object.DestroyImmediate(mat);
        var r = new CircleShot { tex = t };
        var p = t.GetPixels32();
        float half = px / 2f; var dist = new List<float>(); int lit = 0;
        for (int y = 0; y < px; y++) for (int x = 0; x < px; x++)
            {
                float g = C.Gray(p[y * px + x]); r.maxGray = Mathf.Max(r.maxGray, g);
                if (g < 40) continue;
                lit++; dist.Add(new Vector2(x + 0.5f - half, y + 0.5f - half).magnitude / half);
            }
        r.coverage = 100f * lit / (px * px);
        if (dist.Count > 0)
        {
            dist.Sort();
            r.ringR = dist[dist.Count / 2];
            r.ringW = dist[(int)(dist.Count * 0.95f)] - dist[(int)(dist.Count * 0.05f)];
        }
        if (r.ringR > 0)
        {
            int flips = 0; bool prev = false;
            for (int i = 0; i <= 720; i++)
            {
                float a = i * Mathf.PI * 2 / 720;
                int x = Mathf.Clamp((int)(half + Mathf.Cos(a) * r.ringR * half), 0, px - 1), y = Mathf.Clamp((int)(half + Mathf.Sin(a) * r.ringR * half), 0, px - 1);
                bool on = C.Gray(p[y * px + x]) >= 40;
                if (i > 0 && on != prev) flips++;
                prev = on;
            }
            r.dashes = flips / 2;
        }
        return r;
    }

    public static bool GraphHas(string path, string nodeType) => File.Exists(path) && File.ReadAllText(path).Contains("UnityEditor.ShaderGraph." + nodeType + "\""); // 셰이더 그래프 파일 내 특정 노드 포함 여부 확인

    [MenuItem(C.MENU + "1-2. 마법진 검사 — 링 · 마디 · 텍스처 0장", priority = 12)]
    public static void CheckCircle() // 마법진 셰이더의 링 반지름, 마디 개수 및 텍스처 미사용 여부 검증
    {
        if (C.Busy("1-2")) return;
        var mat = AssetDatabase.LoadAssetAtPath<Material>(C.MATERIAL);
        var sh = AssetDatabase.LoadAssetAtPath<Shader>(C.GRAPH);
        if (mat == null || sh == null) { Debug.LogWarning("[검증] 1-2 SG_MagicCircle · M_MagicCircle이 없다 — 1-1 먼저"); return; }
        if (ShaderUtil.ShaderHasError(sh)) { Debug.LogWarning("[검증] 1-2 SG_MagicCircle에 오류가 있다 — 그래프 창의 빨간 노드를 확인"); return; }
        mat.shader = sh;
        var s = ShootCircle(mat);
        bool polar = GraphHas(C.GRAPH, "PolarCoordinatesNode"), split = GraphHas(C.GRAPH, "SplitNode"), smooth = GraphHas(C.GRAPH, "SmoothstepNode"), sine = GraphHas(C.GRAPH, "SineNode"), time = GraphHas(C.GRAPH, "TimeNode");
        int texCount = mat.GetTexturePropertyNames().Count(n => mat.GetTexture(n) != null);
        float wantR = mat.HasProperty("_RingRadius") ? mat.GetFloat("_RingRadius") : G.RING_RADIUS;
        float wantW = mat.HasProperty("_RingWidth") ? mat.GetFloat("_RingWidth") : G.RING_WIDTH;
        int wantD = mat.HasProperty("_Spokes") ? Mathf.RoundToInt(mat.GetFloat("_Spokes")) : (int)G.SPOKES;
        bool full = s.coverage > 90;
        bool empty = s.coverage < 0.5f;
        bool ringOk = !full && Mathf.Abs(s.ringR - wantR) < 0.05f && s.ringW < 0.3f;
        bool dashOk = s.dashes == wantD;

        var sb = new StringBuilder("[검증] 1-2 마법진 — 측정 무대 · 크기 4유닛 = 200픽셀 · 가장자리 = 1 (Polar의 R과 같은 눈금)\n");
        sb.AppendLine("| 항목 | 지금 | 기대 | 판정 |\n|---|---|---|---|");
        sb.AppendLine($"| 칠해진 넓이 | {s.coverage:0.0}% | 링만 (약 10%) | {(full ? "⚠ 네모 전체 — Alpha가 비어 있다" : empty ? "⚠ 아무것도 안 보인다 — 마디를 곱했다면 Step의 Edge(기본값 1)를 0으로" : "✓")} |");
        sb.AppendLine($"| 링 반지름 | {(full || empty ? "—" : s.ringR.ToString("0.00"))} | RingRadius {wantR:0.00} | {(ringOk ? "✓" : full ? "— Alpha부터" : empty ? "— 위 줄부터" : "⚠ Polar의 Center (0.5, 0.5) · Subtract 순서(R − RingRadius) · One Minus 확인")} |");
        sb.AppendLine($"| 링 두께 (밝은 픽셀 5~95%) | {s.ringW:0.000} | RingWidth × 2 = {wantW * 2:0.000} 안쪽 | ℹ Smoothstep이 가장자리를 부드럽게 줄인다 |");
        sb.AppendLine($"| 마디 수 | {s.dashes} | Spokes {wantD} | {(dashOk ? "✓" : full ? "— Alpha부터" : empty ? "— 위 줄부터" : s.dashes == 0 ? "ℹ 아직 마디 없음 — 링만 이었으면 정상. 마디를 이었는데 0이면 Step의 Edge(기본값 1)를 0으로" : "⚠ Multiply(× 6.28)가 빠졌거나 Split의 G가 아닌 R을 이었다")} |");
        sb.AppendLine($"| 노드 | Polar {(polar ? "✓" : "✗")} · Split {(split ? "✓" : "✗")} · Smoothstep {(smooth ? "✓" : "✗")} · Time {(time ? "✓" : "✗")} · Sine {(sine ? "✓" : "✗")} | | |");
        sb.AppendLine($"| 머티리얼의 텍스처 | {texCount}장 | 0장 | {(texCount == 0 ? "✓ 무늬는 전부 계산" : "⚠")} |");
        C.SavePng(s.tex, C.CAPTURES + "/week12_circle_check.png");
        Object.DestroyImmediate(s.tex);
        AssetDatabase.ImportAsset(C.CAPTURES + "/week12_circle_check.png");
        var player = GameObject.FindWithTag("Player");
        if (player != null && player.transform.Find(C.CIRCLE) == null) PlaceCircle(mat);
        sb.Append($"        그림: {C.CAPTURES}/week12_circle_check.png · 씬: Player 아래 '{C.CIRCLE}'\n");
        sb.Append(dashOk && ringOk ? "        ── 다음 ── Play → 1-3 측정 #1" : "        ── 다음 ── (직접) 마디 노드 4개 · 맥동 노드 4개 → Save Asset → 1-2 다시");
        C.Save("c12", (ringOk ? "1" : "0") + (dashOk ? "1" : "0") + (texCount == 0 ? "1" : "0"));
        if (ringOk && dashOk) Debug.Log(sb.ToString()); else Debug.LogWarning(sb.ToString());
    }

    public static void EnsureFxMaterials() // 파티클 및 트레일용 절차적 셰이더 그래프와 머티리얼 생성
    {
        if (!File.Exists(C.FX_ADD_GRAPH)) G.BuildFxDot(C.FX_ADD_GRAPH, "Additive");
        if (!File.Exists(C.FX_ALPHA_GRAPH)) G.BuildFxDot(C.FX_ALPHA_GRAPH, "Alpha");
        var add = AssetDatabase.LoadAssetAtPath<Shader>(C.FX_ADD_GRAPH);
        var alpha = AssetDatabase.LoadAssetAtPath<Shader>(C.FX_ALPHA_GRAPH);
        Mat(C.FX_SPARK_MAT_PATH, add, Color.white);
        Mat(C.FX_FLASH_MAT, add, C.Hdr(new Color(1f, 0.85f, 0.6f), 2));
        Mat(C.FX_SMOKE_MAT, alpha, Color.white);
        var trail = AssetDatabase.LoadAssetAtPath<Material>(C.TRAIL_MAT);
        if (trail == null)
        {
            trail = new Material(Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default"));
            AssetDatabase.CreateAsset(trail, C.TRAIL_MAT);
        }
        AssetDatabase.SaveAssets();
    }

    static Material Mat(string path, Shader sh, Color tint) // 지정 경로에 머티리얼 에셋 생성 및 색상 설정
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null) return m;
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        m = new Material(sh); m.SetColor("_Tint", tint);
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    [MenuItem(C.MENU + "2-1. 파티클 실험대 만들기 — 재료 · 실험용 Particle System", priority = 21)]
    public static void MakeLab() // 플레이어 옆에 2D 파티클 테스트용 실험대 오브젝트 생성
    {
        if (C.Busy("2-1")) return;
        EnsureFxMaterials();
        var old = GameObject.Find(C.LAB);
        if (old != null && !EditorUtility.DisplayDialog("2-1", "실험대가 이미 있습니다. 처음 값으로 다시 만들까요?", "다시 만들기", "취소")) return;
        if (old != null) Undo.DestroyObjectImmediate(old);
        var player = GameObject.FindWithTag("Player");
        var go = new GameObject(C.LAB);
        Undo.RegisterCreatedObjectUndo(go, "Particle Lab");
        go.transform.position = (player ? player.transform.position : Vector3.zero) + new Vector3(3, 0, 0);
        var ps = go.AddComponent<ParticleSystem>();
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(C.FX_SPARK_MAT_PATH);
        r.sortingLayerName = "FX";
        var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = 0.2f;
        EditorSceneManager_MarkDirty();
        Selection.activeGameObject = go;
        SceneView.lastActiveSceneView?.Frame(new Bounds(go.transform.position, Vector3.one * 8), false);
        var m = ps.main; var e = ps.emission;
        Debug.Log($"[실습] 2-1 '{C.LAB}' — 플레이어 오른쪽 3유닛 · Hierarchy에서 선택하면 Scene 창에서 재생된다\n" +
                  "| 모듈 | 지금 값 (Unity 기본값) |\n|---|---|\n" +
                  $"| Main | Duration {m.duration} · Looping {m.loop} · Start Lifetime {m.startLifetime.constant} · Start Speed {m.startSpeed.constant} · Start Size {m.startSize.constant} · Max Particles {m.maxParticles} |\n" +
                  $"| Emission | Rate over Time {e.rateOverTime.constant} · Bursts {e.burstCount}개 |\n" +
                  "| Shape | Circle · Radius 0.2 (기본 Cone은 Z축 = 화면 안쪽으로 쏜다 — 2D에서는 제자리처럼 보인다) |\n" +
                  "| Renderer | M_FX_Spark (텍스처 없이 동그란 점) · Sorting Layer FX |\n" +
                  "        ── 다음 ── (직접) 표의 값으로 바꿔 가며 Scene 창에서 보기 → 2-2 측정 #2");
    }

    static int CountAt(ParticleSystem ps, float t) // 파티클 시스템을 특정 시점까지 시뮬레이션하고 활성 파티클 수 반환
    {
        ps.Simulate(t, true, true, true);
        int n = ps.particleCount;
        foreach (var c in ps.GetComponentsInChildren<ParticleSystem>()) if (c != ps) n += c.particleCount;
        return n;
    }

    static ParticleSystem Probe(string name, Action<ParticleSystem> setup) // 고정 시드 기반 테스트용 파티클 시스템 인스턴스 생성
    {
        var go = new GameObject(name) { hideFlags = HideFlags.DontSave };
        go.transform.position = C.STAGE;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ps.useAutoRandomSeed = false; ps.randomSeed = 12;
        var r = go.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(C.FX_SPARK_MAT_PATH); r.sortingLayerName = "FX";
        var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = 0.2f;
        var m = ps.main; m.loop = true; m.duration = 5; m.startSpeed = 2; m.startSize = 0.25f; m.playOnAwake = false;
        setup(ps);
        return ps;
    }

    [MenuItem(C.MENU + "2-2. 측정 #2 — Rate over Time과 Burst · 동시에 몇 개 (Simulate)", priority = 22)]
    public static void Measure2() // 방출 방식별 시간 경과에 따른 동시 생존 파티클 수 시뮬레이션 측정
    {
        if (C.Busy("측정 #2")) return;
        EnsureFxMaterials();
        float[] ts = { 0.1f, 0.6f, 1.2f, 1.8f, 2.5f, 4f, 6f };
        var rows = new (string name, string rule, Action<ParticleSystem> setup)[]
        {
            ("Ⓐ Rate 20 · Lifetime 1", "20 × 1 = 20", ps => { var m = ps.main; m.startLifetime = 1; var e = ps.emission; e.rateOverTime = 20; }),
            ("Ⓑ Rate 20 · Lifetime 2", "20 × 2 = 40", ps => { var m = ps.main; m.startLifetime = 2; var e = ps.emission; e.rateOverTime = 20; }),
            ("Ⓒ Burst 20 (0초) · Lifetime 1 · Looping 끔", "0초에 20 → 1초에 0", ps => { var m = ps.main; m.startLifetime = 1; m.loop = false; var e = ps.emission; e.rateOverTime = 0; e.SetBursts(new[] { new ParticleSystem.Burst(0, 20) }); }),
            ("Ⓓ Burst 20 · Cycles 3 · 간격 0.5초", "0 · 0.5 · 1.0초에 20씩", ps => { var m = ps.main; m.startLifetime = 1; m.loop = false; var e = ps.emission; e.rateOverTime = 0; e.SetBursts(new[] { new ParticleSystem.Burst(0, 20, 3, 0.5f) }); }),
            ("Ⓔ Rate 400 · Lifetime 5 · Max Particles 1000", "400 × 5 = 2000 → 1000에서 막힘", ps => { var m = ps.main; m.startLifetime = 5; m.maxParticles = 1000; var e = ps.emission; e.rateOverTime = 400; }),
        };
        var sb = new StringBuilder("[측정] #2 동시에 살아 있는 파티클 수 — 같은 시드 · Simulate(고정 시간 간격) · 실행마다 같은 값\n");
        sb.AppendLine("| 설정 | " + string.Join(" | ", ts.Select(t => $"{t}초")) + " | 계산 |");
        sb.AppendLine("|---|" + string.Concat(ts.Select(_ => "---|")) + "---|");
        var shots = new List<Texture2D>();
        var cam = C.Cam(C.STAGE, 3f);
        foreach (var (name, rule, setup) in rows)
        {
            var ps = Probe("CG2 #2 " + name, setup);
            sb.AppendLine($"| {name} | " + string.Join(" | ", ts.Select(t => CountAt(ps, t).ToString())) + $" | {rule} |");
            if (name.StartsWith("Ⓐ") || name.StartsWith("Ⓒ"))
                foreach (var t in new[] { 0.1f, 0.6f, 1.2f }) { CountAt(ps, t); shots.Add(C.Shoot(cam, 160, 160)); }
            Object.DestroyImmediate(ps.gameObject);
        }
        var lab = GameObject.Find(C.LAB)?.GetComponent<ParticleSystem>();
        if (lab != null)
        {
            var copy = Object.Instantiate(lab.gameObject); copy.hideFlags = HideFlags.DontSave; copy.transform.position = C.STAGE;
            var ps = copy.GetComponent<ParticleSystem>(); ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); ps.useAutoRandomSeed = false; ps.randomSeed = 12;
            var m = ps.main; var e = ps.emission;
            sb.AppendLine($"| 내 실험대 (Rate {e.rateOverTime.constant} · Lifetime {m.startLifetime.constant} · Bursts {e.burstCount}) | " + string.Join(" | ", ts.Select(t => CountAt(ps, t).ToString())) + $" | {e.rateOverTime.constant} × {m.startLifetime.constant} = {e.rateOverTime.constant * m.startLifetime.constant:0} |");
            Object.DestroyImmediate(copy);
        }
        Object.DestroyImmediate(cam.gameObject);
        var strip = C.Strip(shots.ToArray());
        C.SavePng(strip, C.CAPTURES + "/week12_rate_vs_burst.png");
        foreach (var t in shots) Object.DestroyImmediate(t); Object.DestroyImmediate(strip);
        AssetDatabase.ImportAsset(C.CAPTURES + "/week12_rate_vs_burst.png");
        sb.AppendLine("        읽는 법: Rate는 1초에 몇 개를 '계속' 내보내나, Burst는 '한 순간'에 몇 개. 동시에 보이는 수 ≈ Rate × Lifetime");
        sb.Append($"        그림: {C.CAPTURES}/week12_rate_vs_burst.png (왼쪽 3장 Ⓐ 0.1 · 0.6 · 1.2초 / 오른쪽 3장 Ⓒ 같은 시각)\n        ── 다음 ── 3-1");
        C.Save("m2", sb.ToString());
        Debug.Log(sb.ToString());
    }

    public static readonly string[] LAYERS = { "Flash", "Debris", "Smoke" }; // 폭발 이펙트 하위 계층 이름 배열

    [MenuItem(C.MENU + "3-1. 폭발 프리팹 뼈대 만들기 — 빈 층 3개 (섬광 · 파편 · 연기)", priority = 31)]
    public static void MakeSkeleton() // 섬광·파편·연기 3계층 구조의 폭발 프리팹 생성
    {
        if (C.Busy("3-1")) return;
        EnsureFxMaterials();
        if (File.Exists(C.EXPLOSION) && !EditorUtility.DisplayDialog("3-1", "FX_Explosion이 이미 있습니다. 빈 뼈대로 다시 만들까요? 넣은 값이 지워집니다.", "다시 만들기", "취소")) return;
        var root = BuildSkeleton();
        Directory.CreateDirectory(Path.GetDirectoryName(C.EXPLOSION));
        PrefabUtility.SaveAsPrefabAsset(root, C.EXPLOSION);
        Object.DestroyImmediate(root);
        AssetDatabase.OpenAsset(AssetDatabase.LoadAssetAtPath<GameObject>(C.EXPLOSION));
        Debug.Log("[실습] 3-1 FX_Explosion — 부모 1 + 층 3 (프리팹 편집 화면이 열렸다)\n" +
                  "| 오브젝트 | 머티리얼 | 정렬 (FX) | 지금 |\n|---|---|---|---|\n" +
                  "| FX_Explosion (부모) | 그리지 않음 | | Duration 1.6 · Looping 끔 · Stop Action **Destroy** (끝나면 스스로 지운다) |\n" +
                  "| Flash 섬광 | M_FX_Flash (HDR Intensity 2) | 2 (맨 앞) | 비어 있다 — Rate 0 · Burst 없음 |\n" +
                  "| Debris 파편 | M_FX_Spark (더하기) | 1 | 비어 있다 |\n" +
                  "| Smoke 연기 | M_FX_Smoke (알파) | 0 (맨 뒤) | 비어 있다 |\n" +
                  "        ── 다음 ── (직접) 층마다 표의 값 → 저장 → 3-2 측정 #3");
    }

    static GameObject BuildSkeleton() // 3계층 파티클 시스템이 포함된 폭발 루트 게임오브젝트 구성
    {
        var root = new GameObject("FX_Explosion");
        var ps = root.AddComponent<ParticleSystem>();
        var m = ps.main; m.duration = 1.6f; m.loop = false; m.startLifetime = 0.1f; m.startSpeed = 0; m.stopAction = ParticleSystemStopAction.Destroy; m.playOnAwake = true;
        var e = ps.emission; e.enabled = false;
        var sh = ps.shape; sh.enabled = false;
        root.GetComponent<ParticleSystemRenderer>().enabled = false;
        var mats = new[] { C.FX_FLASH_MAT, C.FX_SPARK_MAT_PATH, C.FX_SMOKE_MAT };
        int[] order = { 2, 1, 0 };
        for (int i = 0; i < 3; i++)
        {
            var go = new GameObject(LAYERS[i]); go.transform.SetParent(root.transform, false);
            var c = go.AddComponent<ParticleSystem>();
            var cm = c.main; cm.duration = 1.6f; cm.loop = false; cm.playOnAwake = true;
            var ce = c.emission; ce.rateOverTime = 0;
            var csh = c.shape; csh.shapeType = ParticleSystemShapeType.Circle; csh.radius = 0.1f;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(mats[i]); r.sortingLayerName = "FX"; r.sortingOrder = order[i];
        }
        return root;
    }

    static AnimationCurve Line(float a, float b) => AnimationCurve.Linear(0, a, 1, b); // 시작과 끝 값을 잇는 직선 커브 생성

    static Gradient Grad((Color c, float t)[] cs, (float a, float t)[] al) // 색상 및 알파 키 배열로 그라디언트 생성
    {
        var g = new Gradient();
        g.SetKeys(cs.Select(k => new GradientColorKey(k.c, k.t)).ToArray(), al.Select(k => new GradientAlphaKey(k.a, k.t)).ToArray());
        return g;
    }

    public static void ApplyAnswer(GameObject root) // 폭발 프리팹 3계층에 정답 파티클 파라미터 일괄 적용
    {
        var f = root.transform.Find("Flash").GetComponent<ParticleSystem>();
        { var m = f.main; m.startLifetime = 0.12f; m.startSpeed = 0; m.startSize = 2.4f; m.startColor = new Color(1f, 0.95f, 0.8f); m.simulationSpace = ParticleSystemSimulationSpace.Local; m.maxParticles = 10;
          var e = f.emission; e.rateOverTime = 0; e.SetBursts(new[] { new ParticleSystem.Burst(0, 1) });
          var sh = f.shape; sh.enabled = false;
          var s = f.sizeOverLifetime; s.enabled = true; s.size = new ParticleSystem.MinMaxCurve(1, Line(0.6f, 1.3f));
          var c = f.colorOverLifetime; c.enabled = true; c.color = Grad(new[] { (Color.white, 0f), (Color.white, 1f) }, new[] { (1f, 0f), (0f, 1f) }); }
        var d = root.transform.Find("Debris").GetComponent<ParticleSystem>();
        { var m = d.main; m.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.6f); m.startSpeed = new ParticleSystem.MinMaxCurve(6, 10); m.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.22f); m.startColor = Color.white; m.simulationSpace = ParticleSystemSimulationSpace.World;
          var e = d.emission; e.rateOverTime = 0; e.SetBursts(new[] { new ParticleSystem.Burst(0, 30) });
          var sh = d.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = 0.1f;
          var v = d.velocityOverLifetime; v.enabled = true; v.speedModifier = new ParticleSystem.MinMaxCurve(1, Line(1f, 0.15f));
          var s = d.sizeOverLifetime; s.enabled = true; s.size = new ParticleSystem.MinMaxCurve(1, Line(1f, 0.3f));
          var c = d.colorOverLifetime; c.enabled = true; c.color = Grad(new[] { (new Color(1f, 0.9f, 0.4f), 0f), (new Color(1f, 0.45f, 0.1f), 0.4f), (new Color(0.4f, 0.05f, 0f), 1f) }, new[] { (1f, 0f), (1f, 0.6f), (0f, 1f) });
          var r = d.GetComponent<ParticleSystemRenderer>(); r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = 0.04f; r.lengthScale = 1; }
        var k = root.transform.Find("Smoke").GetComponent<ParticleSystem>();
        { var m = k.main; m.startLifetime = new ParticleSystem.MinMaxCurve(1.0f, 1.5f); m.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.0f); m.startSize = new ParticleSystem.MinMaxCurve(0.8f, 1.3f); m.startColor = new Color(0.35f, 0.33f, 0.32f, 0.6f); m.simulationSpace = ParticleSystemSimulationSpace.World;
          var e = k.emission; e.rateOverTime = 0; e.SetBursts(new[] { new ParticleSystem.Burst(0.05f, 8) });
          var sh = k.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = 0.3f;
          var s = k.sizeOverLifetime; s.enabled = true; s.size = new ParticleSystem.MinMaxCurve(1, Line(0.5f, 1.6f));
          var c = k.colorOverLifetime; c.enabled = true; c.color = Grad(new[] { (Color.white, 0f), (Color.white, 1f) }, new[] { (0f, 0f), (1f, 0.15f), (0f, 1f) });
          var n = k.noise; n.enabled = true; n.strength = 0.3f; n.frequency = 0.6f; n.scrollSpeed = 0.3f; }
    }

    [MenuItem(C.MENU + "(막혔을 때) 3단계 폭발 정답 값 넣기", priority = 97)]
    public static void AnswerExplosion() // 폭발 프리팹을 정답 설정으로 덮어쓰기
    {
        if (C.Busy("정답 폭발")) return;
        EnsureFxMaterials();
        if (!EditorUtility.DisplayDialog("정답 폭발", "FX_Explosion을 3단계 정답 값으로 다시 만듭니다.", "바꾸기", "취소")) return;
        var root = BuildSkeleton();
        ApplyAnswer(root);
        Directory.CreateDirectory(Path.GetDirectoryName(C.EXPLOSION));
        PrefabUtility.SaveAsPrefabAsset(root, C.EXPLOSION);
        Object.DestroyImmediate(root);
        Debug.Log("[막혔을 때] FX_Explosion → 3단계 정답 값 · 3-2 측정 #3");
    }

    public struct LayerShot { public float cover, bright, radius; public int count; } // 폭발 계층별 시점 측정 데이터 구조체

    static LayerShot Measure(Camera cam, int px, Vector3 center, float half, out Texture2D shot) // 촬영 이미지의 피복률, 최대 밝기 및 확산 반경 산출
    {
        shot = C.Shoot(cam, px, px);
        var p = shot.GetPixels32(); var r = new LayerShot(); var dist = new List<float>(); int lit = 0;
        for (int y = 0; y < px; y++) for (int x = 0; x < px; x++)
            {
                float g = C.Gray(p[y * px + x]); if (g > r.bright) r.bright = g;
                if (g < 12) continue;
                lit++; dist.Add(new Vector2((x + 0.5f) / px - 0.5f, (y + 0.5f) / px - 0.5f).magnitude * 2 * half);
            }
        r.cover = 100f * lit / (px * px);
        if (dist.Count > 0) { dist.Sort(); r.radius = dist[(int)(dist.Count * 0.95f)]; }
        return r;
    }

    [MenuItem(C.MENU + "3-2. 측정 #3 — 세 층이 언제 · 어디까지 보이나 (Simulate)", priority = 32)]
    public static void Measure3() // 폭발 프리팹의 시간대별 3계층 파티클 활성 및 확산 범위 시뮬레이션 측정
    {
        if (C.Busy("측정 #3")) return;
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(C.EXPLOSION);
        if (prefab == null) { Debug.LogWarning("[측정] #3 FX_Explosion이 없다 — 3-1 먼저"); return; }
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        inst.hideFlags = HideFlags.DontSave; inst.transform.position = C.STAGE;
        var root = inst.GetComponent<ParticleSystem>();
        var all = inst.GetComponentsInChildren<ParticleSystem>(true);
        foreach (var ps in all) { ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); ps.useAutoRandomSeed = false; ps.randomSeed = 7; }
        var layers = LAYERS.Select(n => inst.transform.Find(n)?.GetComponent<ParticleSystem>()).ToArray();
        if (root == null || layers.Any(l => l == null)) { Object.DestroyImmediate(inst); Debug.LogWarning("[측정] #3 FX_Explosion 아래에 Flash · Debris · Smoke가 있어야 한다 — 3-1"); return; }

        float[] ts = { 0.03f, 0.1f, 0.25f, 0.5f, 1.0f, 1.5f };
        const float half = 3.5f; const int px = 140;
        var cam = C.Cam(C.STAGE, half);
        var rends = layers.Select(l => l.GetComponent<ParticleSystemRenderer>()).ToArray();
        var res = new LayerShot[4, ts.Length];
        var combined = new List<Texture2D>();
        for (int ti = 0; ti < ts.Length; ti++)
        {
            root.Simulate(ts[ti], true, true, true);
            for (int li = 0; li < 4; li++)
            {
                for (int k = 0; k < 3; k++) rends[k].enabled = li == 3 || li == k;
                res[li, ti] = Measure(cam, px, C.STAGE, half, out var shot);
                res[li, ti].count = li < 3 ? layers[li].particleCount : layers.Sum(l => l.particleCount);
                if (li == 3) combined.Add(shot); else Object.DestroyImmediate(shot);
            }
        }
        foreach (var r in rends) r.enabled = true;
        Object.DestroyImmediate(cam.gameObject);
        var stopAction = root.main.stopAction;
        Object.DestroyImmediate(inst);

        string[] names = { "Flash 섬광", "Debris 파편", "Smoke 연기", "합친 폭발" };
        var sb = new StringBuilder("[측정] #3 폭발의 세 층 — 같은 시드 · Simulate · 측정 무대(검은 배경) · 화면 7 × 7유닛\n");
        sb.AppendLine("| 층 · 값 | " + string.Join(" | ", ts.Select(t => $"{t}초")) + " |");
        sb.AppendLine("|---|" + string.Concat(ts.Select(_ => "---|")));
        for (int li = 0; li < 4; li++)
        {
            sb.AppendLine($"| {names[li]} — 덮은 넓이 | " + string.Join(" | ", Enumerable.Range(0, ts.Length).Select(ti => $"{res[li, ti].cover:0.0}%")) + " |");
            if (li < 3) sb.AppendLine($"| {names[li]} — 가장 밝은 값 · 퍼진 반경 | " + string.Join(" | ", Enumerable.Range(0, ts.Length).Select(ti => res[li, ti].count == 0 ? "—" : $"{res[li, ti].bright:0} · {res[li, ti].radius:0.0}")) + " |");
            sb.AppendLine($"| {names[li]} — 파티클 수 | " + string.Join(" | ", Enumerable.Range(0, ts.Length).Select(ti => res[li, ti].count.ToString())) + " |");
        }
        bool flashShort = res[0, 0].count > 0 && res[0, 2].count == 0;
        bool debrisSpread = res[1, 2].radius > res[1, 0].radius + 0.5f && res[1, 2].count > 0;
        bool smokeLong = res[2, 4].count > 0;
        bool bright = res[0, 0].bright > res[2, 3].bright;
        sb.AppendLine($"| 판정 | {(flashShort ? "✓" : "⚠")} 섬광은 0.25초 전에 끝난다 · {(debrisSpread ? "✓" : "⚠")} 파편이 퍼진다 · {(smokeLong ? "✓" : "⚠")} 연기가 1초까지 남는다 · {(res[0, 0].count == 0 ? "— 섬광 비어 있음" : bright ? "ℹ 섬광이 가장 밝은 층" : "ℹ 섬광이 연기보다 어둡다 — M_FX_Flash Tint 확인")} · Stop Action {stopAction} |");
        var strip = C.Strip(combined.ToArray());
        C.SavePng(strip, C.CAPTURES + "/week12_explosion_layers.png");
        foreach (var t in combined) Object.DestroyImmediate(t); Object.DestroyImmediate(strip);
        AssetDatabase.ImportAsset(C.CAPTURES + "/week12_explosion_layers.png");
        sb.AppendLine("        읽는 법: 층마다 화면을 차지하는 시간이 다르다. 섬광 = 처음 0.1초 · 파편 = 0.1~0.5초 · 연기 = 그 뒤. 하나만 쓰면 빈 시간대가 생긴다");
        sb.Append($"        그림: {C.CAPTURES}/week12_explosion_layers.png (합친 폭발 {string.Join(" · ", ts.Select(t => t + "초"))})\n        ── 다음 ── 4-1");
        C.Save("m3", sb.ToString()); C.Save("m3_ok", flashShort && debrisSpread && smokeLong ? "1" : "0");
        if (flashShort && debrisSpread && smokeLong) Debug.Log(sb.ToString()); else Debug.LogWarning(sb.ToString());
    }

    public static TrailRenderer AddTrail(GameObject proj) // 발사체 프리팹에 기본 TrailRenderer 설정 추가
    {
        EnsureFxMaterials();
        var tr = proj.GetComponent<TrailRenderer>(); if (tr == null) tr = proj.AddComponent<TrailRenderer>();
        tr.time = 0.15f;
        tr.widthCurve = AnimationCurve.Linear(0, 0.12f, 1, 0f);
        tr.colorGradient = Grad(new[] { (new Color(1f, 0.95f, 0.6f), 0f), (new Color(1f, 0.5f, 0.1f), 1f) }, new[] { (1f, 0f), (0f, 1f) });
        tr.minVertexDistance = 0.05f;
        tr.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(C.TRAIL_MAT);
        tr.sortingLayerName = "FX"; tr.sortingOrder = -1;
        return tr;
    }

    public static void AddEmbers(GameObject enemyRoot) // 적 루트 하위에 불씨 파티클 시스템 구성 추가
    {
        var t = enemyRoot.transform.Find("Embers");
        GameObject go = t ? t.gameObject : new GameObject("Embers");
        go.transform.SetParent(enemyRoot.transform, false);
        var ps = go.GetComponent<ParticleSystem>(); if (ps == null) ps = go.AddComponent<ParticleSystem>();
        var m = ps.main; m.loop = true; m.duration = 1; m.playOnAwake = false; m.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.7f); m.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 0.8f);
        m.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.12f); m.startColor = new Color(1f, 0.55f, 0.15f); m.simulationSpace = ParticleSystemSimulationSpace.World; m.maxParticles = 60;
        var e = ps.emission; e.rateOverTime = 40;
        var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.SpriteRenderer; sh.spriteRenderer = enemyRoot.GetComponent<SpriteRenderer>();
        var v = ps.velocityOverLifetime; v.enabled = true; v.space = ParticleSystemSimulationSpace.World; v.x = new ParticleSystem.MinMaxCurve(0); v.y = new ParticleSystem.MinMaxCurve(0.8f); v.z = new ParticleSystem.MinMaxCurve(0);
        var c = ps.colorOverLifetime; c.enabled = true; c.color = Grad(new[] { (Color.white, 0f), (new Color(1f, 0.3f, 0.05f), 1f) }, new[] { (1f, 0f), (0f, 1f) });
        var r = go.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(C.FX_SPARK_MAT_PATH); r.sortingLayerName = "FX"; r.sortingOrder = 0;
    }

    [MenuItem(C.MENU + "4-2. 적에 불씨 · 사망 폭발 붙이기 — Enemy 프리팹", priority = 42)]
    public static void AttachDeathFx() // Enemy 프리팹 및 씬 내 적 오브젝트에 불씨 파티클과 사망 폭발 프리팹 연결
    {
        if (C.Busy("4-2")) return;
        EnsureFxMaterials();
        var fx = AssetDatabase.LoadAssetAtPath<GameObject>(C.EXPLOSION);
        if (fx == null) { Debug.LogWarning("[실습] 4-2 FX_Explosion이 없다 — 3단계 먼저"); return; }
        var root = PrefabUtility.LoadPrefabContents(C.ENEMY_PREFAB);
        AddEmbers(root);
        var ai = root.GetComponent("EnemyAI");
        var so = ai ? new SerializedObject(ai) : null;
        var prop = so?.FindProperty("deathFx");
        if (prop != null) { prop.objectReferenceValue = fx; so.ApplyModifiedPropertiesWithoutUndo(); }
        PrefabUtility.SaveAsPrefabAsset(root, C.ENEMY_PREFAB);
        PrefabUtility.UnloadPrefabContents(root);
        int scene = 0;
        foreach (var b in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (b == null || b.GetType().Name != "EnemyAI" || PrefabUtility.GetCorrespondingObjectFromSource(b.gameObject) != null) continue;
            Undo.RegisterFullObjectHierarchyUndo(b.gameObject, "Embers");
            AddEmbers(b.gameObject);
            var sso = new SerializedObject(b); var sp = sso.FindProperty("deathFx");
            if (sp != null) { sp.objectReferenceValue = fx; sso.ApplyModifiedProperties(); }
            scene++;
        }
        if (scene > 0) EditorSceneManager_MarkDirty();
        var sb = new StringBuilder("[실습] 4-2 Enemy 프리팹\n| 붙인 것 | 값 |\n|---|---|\n");
        sb.AppendLine("| Embers (자식 Particle System) | Shape = Sprite Renderer(몸 그림) · Rate 40 · 위로 0.8 · 주황 → 붉게 · 처음엔 꺼짐(Play On Awake 끔) |");
        sb.AppendLine(prop != null ? $"| EnemyAI.deathFx | FX_Explosion ✓ |\n| 씬에 미리 놓인 적 | {scene}마리 — 프리팹과 연결이 끊겨 있어 같은 Embers · deathFx를 직접 붙였다 → 씬 저장(Ctrl+S) |" : "| EnemyAI.deathFx | ⚠ 필드가 없다 — EnemyAI 코드에 `[SerializeField] GameObject deathFx;`를 먼저 넣고 저장 → 4-2 다시 |");
        sb.Append("        ── 다음 ── Play → 4-3 측정 #5");
        if (prop != null) Debug.Log(sb.ToString()); else Debug.LogWarning(sb.ToString());
    }
}