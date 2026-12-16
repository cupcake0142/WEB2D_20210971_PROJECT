using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using C = Week10Common;
using Object = UnityEngine.Object;

public static class Week10Measure
{
    class Step { public Action act; public int wait; } // 프레임 단위 실행 단계 구조체
    static readonly Queue<Step> _steps = new(); // 측정 작업 대기열
    static int _until; // 다음 단계 실행 목표 프레임
    static Action _onAbort; // 중단 시 복구 콜백

    static void Run(Action onAbort) // 프레임 단위 측정 루프 시작
    {
        _onAbort = onAbort;
        _until = Time.frameCount + 30;
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
    }

    static void Then(Action a, int wait = 6) => _steps.Enqueue(new Step { act = a, wait = wait }); // 실행 대기열에 다음 작업 추가

    static void Tick() // 매 에디터 프레임마다 대기열 작업 순차 처리
    {
        if (!EditorApplication.isPlaying) { Halt(); _onAbort?.Invoke(); Debug.LogWarning("[측정] Play가 끝나 중단했다."); return; }
        if (Time.frameCount < _until) return;
        if (_steps.Count == 0) { Halt(); return; }
        var s = _steps.Dequeue();
        try { s.act(); }
        catch (Exception e) { Halt(); _onAbort?.Invoke(); Debug.LogException(e); return; }
        _until = Time.frameCount + s.wait;
    }

    static void Halt() { EditorApplication.update -= Tick; _steps.Clear(); } // 업데이트 구독 해제 및 대기열 초기화

    static bool NeedPlay(string title) // 플레이 모드 및 중복 실행 여부 확인
    {
        if (EditorApplication.isPlaying && _steps.Count == 0) return false;
        EditorUtility.DisplayDialog(title, _steps.Count > 0 ? "측정이 이미 진행 중입니다." : "Play 중에 실행하세요.", "확인");
        return true;
    }

    class Freeze // 측정 중 게임 시간 및 깜빡임 정지 클래스
    {
        readonly float _ts; // 측정 전 시간 배율 백업
        readonly List<Behaviour> _off = new(); // 임시 비활성화된 컴포넌트 목록
        public Freeze() // 게임 시간 정지 및 횃불 깜빡임 비활성화
        {
            _ts = Time.timeScale; Time.timeScale = 0;
            foreach (var b in Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
                if (b.enabled && b.GetType().Name == "CG2Torch") { b.enabled = false; _off.Add(b); }
        }
        public void End() // 비활성화 컴포넌트 및 시간 배율 복구
        {
            foreach (var b in _off) if (b) b.enabled = true;
            if (EditorApplication.isPlaying) Time.timeScale = _ts;
        }
    }

    static SpriteRenderer Dummy(string name, Vector3 pos, Material mat, string tagFrom = "Enemy") // 측정용 더미 스프라이트 생성
    {
        Sprite sp = null;
        if (tagFrom == "Player") sp = GameObject.FindWithTag("Player")?.GetComponent<SpriteRenderer>()?.sprite;
        if (sp == null) sp = AssetDatabase.LoadAssetAtPath<GameObject>(C.ENEMY_PREFAB).GetComponent<SpriteRenderer>().sprite;
        var go = new GameObject(name) { hideFlags = HideFlags.DontSave };
        go.transform.position = pos;
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sp;
        sr.sortingLayerName = "Entity";
        sr.sharedMaterial = mat;
        return sr;
    }

    static void SetFlash(SpriteRenderer sr, float amount, float intensity = float.NaN) // MaterialPropertyBlock으로 플래시 강도 및 HDR 색상 설정
    {
        var mpb = new MaterialPropertyBlock();
        sr.GetPropertyBlock(mpb);
        mpb.SetFloat("_FlashAmount", amount);
        if (!float.IsNaN(intensity)) { float v = Mathf.Pow(2, intensity); mpb.SetColor("_FlashColor", new Color(v, v, v, 1)); }
        sr.SetPropertyBlock(mpb);
    }

    static int GetSrpBatcherDrawCalls() // 유니티 버전별 SRP Batcher 드로우콜 통계 안전 조회
    {
        var prop = typeof(UnityStats).GetProperty("srpBatcherDrawCalls", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        return prop != null ? (int)prop.GetValue(null) : 0;
    }

    [MenuItem(C.MENU + "1-1. 측정 #1 — 지금의 피격 플래시는 보일까 (Play 중)", priority = 11)]
    public static void Measure1() // 기본 피격 플래시 동작 전후 밝기 변화 측정
    {
        if (NeedPlay("측정 #1")) return;
        var fz = new Freeze();
        SpriteRenderer target = null; Camera cam = null; C.Mask mask = null; Texture2D before = null;
        void End() { if (cam) Object.DestroyImmediate(cam.gameObject); mask?.Free(); fz.End(); } // 측정 종료 후 임시 리소스 정리
        Then(() =>
        {
            target = C.NearestEnemy();
            if (target == null) throw new Exception("화면에 적이 없다 — 적이 나온 뒤 다시");
            cam = C.ZoomCamera(target.bounds); mask = new C.Mask(target);
            before = C.Shoot(cam, 320, 320);
            var hr = target.GetComponent<HitReceiver>();
            hr.OnHit();
        });
        Then(() =>
        {
            var after = C.Shoot(cam, 320, 320);
            var a = C.Measure(before, cam, target, mask); var b = C.Measure(after, cam, target, mask);
            float changed = C.ChangedInside(before, after, cam, target, mask);
            var sb = new StringBuilder("[측정] #1 지금의 피격 플래시 — 가장 가까운 적 · HitReceiver.OnHit() 호출 · 게임 정지\n| 항목 | 맞기 전 | 맞은 직후 |\n|---|---|---|\n");
            sb.AppendLine($"| SpriteRenderer.color | (1, 1, 1) | ({target.color.r:0.##}, {target.color.g:0.##}, {target.color.b:0.##}) |");
            sb.AppendLine($"| 그림 안 평균 밝기 (0~255) | {a.inside:0} | {b.inside:0} |");
            sb.AppendLine($"| 그림 안에서 30 이상 바뀐 픽셀 | — | **{changed:0.0}%** |");
            sb.Append("        읽는 법: SpriteRenderer.color는 원래 색에 곱하는 값이다. 흰색(1, 1, 1)을 곱하면 아무것도 바뀌지 않는다\n        ── 다음 ── Stop → (직접) Sprite Lit Shader Graph 만들기 → 1-2");
            C.Save("m1", sb.ToString()); C.Save("m1_changed", changed.ToString("0.0"));
            C.SavePng(before, C.STORE + "/hit_before.png");
            End();
            Debug.Log(sb.ToString());
        }, 1);
        Run(End);
    }

    [MenuItem(C.MENU + "2-2. 측정 #2 — Lerp 계산이 맞을까 (Play 중)", priority = 22)]
    public static void Measure2() // 셰이더 그래프의 단계별 FlashAmount 선형 보간 정확도 검증
    {
        if (NeedPlay("측정 #2")) return;
        var shader = C.StudentShader();
        if (shader == null) { Debug.LogWarning("[측정] #2 SG_HitFlash가 없다 — 1-2"); return; }
        var fz = new Freeze();
        var light = C.Named(C.ENTITY_LIGHT);
        float li = light ? light.intensity : 1; Color lc = light ? light.color : Color.white;
        var pos = new Vector3(60, 60, 0);
        var mat = new Material(shader) { hideFlags = HideFlags.DontSave };
        var sr = Dummy("CG2 Measure Sprite", pos, mat);
        var refSr = Dummy("CG2 Measure Ref", pos + new Vector3(5, 0, 0), C.DefaultMaterial());
        refSr.enabled = false;
        Camera cam = null; C.Mask mask = null;
        var shots = new Dictionary<float, C.Region>();
        C.Region refR = default; float outsideBg = 0; Texture2D t1 = null;
        void End() // 조명 및 임시 측정 오브젝트 원상복구
        {
            if (light) { light.intensity = li; light.color = lc; }
            if (cam) Object.DestroyImmediate(cam.gameObject);
            mask?.Free(); Object.DestroyImmediate(sr.gameObject); Object.DestroyImmediate(refSr.gameObject); Object.DestroyImmediate(mat); fz.End();
        }
        Then(() => { if (light) { light.intensity = 1; light.color = Color.white; } cam = C.ZoomCamera(sr.bounds); mask = new C.Mask(sr); });
        Then(() => { sr.enabled = false; refSr.transform.position = pos; refSr.enabled = true; });
        Then(() => { var t = C.Shoot(cam, 320, 320); refR = C.Measure(t, cam, refSr, mask); Object.DestroyImmediate(t); refSr.enabled = false; sr.enabled = true; }, 1);
        foreach (var a in new[] { 0f, 0.25f, 0.5f, 0.75f, 1f })
        {
            float k = a;
            Then(() => SetFlash(sr, k, 0f));
            Then(() =>
            {
                var t = C.Shoot(cam, 320, 320);
                shots[k] = C.Measure(t, cam, sr, mask);
                if (k == 1f) t1 = t; else Object.DestroyImmediate(t);
            }, 1);
        }
        Then(() => { sr.enabled = false; });
        Then(() =>
        {
            var bg = C.Shoot(cam, 320, 320);
            outsideBg = C.Measure(bg, cam, sr, mask).outside;
            int w = 320, h = 320; float halfH = cam.orthographicSize; Vector2 c = cam.transform.position; var b = sr.bounds;
            var p1 = t1.GetPixels32(); var p0 = bg.GetPixels32(); int n = 0, ch = 0;
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                float wx = c.x - halfH + (x + 0.5f) / w * 2 * halfH, wy = c.y - halfH + (y + 0.5f) / h * 2 * halfH;
                if (wx < b.min.x || wx > b.max.x || wy < b.min.y || wy > b.max.y) continue;
                if (mask.Inside((wx - b.min.x) / b.size.x, (wy - b.min.y) / b.size.y)) continue;
                n++; if (Mathf.Abs(C.Gray(p1[y * w + x]) - C.Gray(p0[y * w + x])) >= 30) ch++;
            }
            float outsidePainted = n > 0 ? 100f * ch / n : 0;
            Object.DestroyImmediate(bg); Object.DestroyImmediate(t1);

            float l0 = shots[0].insideLinear, l1 = shots[1f].insideLinear;
            var sb = new StringBuilder("[측정] #2 Lerp 검사 — 측정용 스프라이트 · 다른 조명 없음 · 캐릭터 전역 조명 흰색 1 · FlashColor 흰색\n");
            sb.AppendLine("| 검사 | 값 | 판정 |\n|---|---|---|");
            float diff0 = Mathf.Abs(shots[0].inside - refR.inside);
            sb.AppendLine($"| FlashAmount 0 = 원래 그림인가 (기본 머티리얼과 밝기 차) | {diff0:0.0} | {(diff0 <= 3 ? "✓" : "⚠ _MainTex 연결 · Reference 확인")} |");
            sb.AppendLine($"| 그림 바깥이 칠해진 비율 (FlashAmount 1) | {outsidePainted:0.0}% | {(outsidePainted <= 1 ? "✓" : "⚠ Sample Texture 2D의 A → Alpha 블록 연결")} |");
            sb.AppendLine("| FlashAmount (T) | 화면 값 (0~255) | 측정 (Linear 밝기) | Lerp 계산 | 차이 |\n|---|---|---|---|---|");
            foreach (var kv in shots)
            {
                float expect = Mathf.Lerp(l0, l1, kv.Key);
                sb.AppendLine($"| {kv.Key:0.00} | {kv.Value.inside:0} | {kv.Value.insideLinear:0.000} | {expect:0.000} | {kv.Value.insideLinear - expect:+0.000;-0.000;0.000} |");
            }
            sb.Append("        Linear 밝기 = 픽셀마다 화면 값을 Linear(0~1)로 바꿔 평균한 값. Lerp 계산 = lerp(T=0 값, T=1 값, T). 셰이더는 Linear 값으로 섞는다\n        ── 다음 ── Stop → 3단계");
            C.Save("m2", sb.ToString()); C.Save("m2_outside", outsidePainted.ToString("0.0"));
            End();
            Debug.Log(sb.ToString());
        }, 1);
        Run(End);
    }

    static readonly (string label, Vector3 pos)[] SPOTS = // 조명 환경별 측정 지점 좌표 목록
    {
        ("횃불 옆 (밝은 곳)", new Vector3(-3.6f, -0.4f, 0)),
        ("기둥 그늘", new Vector3(-0.6f, 3.6f, 0)),
        ("조명 밖 (어두운 곳)", new Vector3(16f, 10f, 0)),
    };

    [MenuItem(C.MENU + "3-1. 측정 #3 — 어두운 곳에서도 하얄까 (Play 중)", priority = 31)]
    public static void Measure3() // 조명 밝기 구역별 HDR 플래시 강도 효과 비교 측정
    {
        if (NeedPlay("측정 #3")) return;
        var shader = C.StudentShader();
        if (shader == null) { Debug.LogWarning("[측정] #3 SG_HitFlash가 없다"); return; }
        var fz = new Freeze();
        var mat = new Material(shader) { hideFlags = HideFlags.DontSave };
        var player = GameObject.FindWithTag("Player"); var ppos = player ? player.transform.position : Vector3.zero;
        if (player) player.transform.position = Vector3.zero;
        var hidden = new List<SpriteRenderer>();
        foreach (var e in Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None)) if (e.CompareTag("Enemy") && e.enabled) { e.enabled = false; hidden.Add(e); }
        var srs = new List<SpriteRenderer>();
        foreach (var s in SPOTS) srs.Add(Dummy("CG2 Measure Sprite", s.pos, mat));
        var rows = new string[SPOTS.Length];
        var vals = new float[SPOTS.Length, 4];
        var ints = new[] { float.NaN, 0f, 1f, 2f };
        void End() // 더미 스프라이트 제거 및 숨긴 적·플레이어 위치 복구
        {
            foreach (var s in srs) if (s) Object.DestroyImmediate(s.gameObject);
            foreach (var e in hidden) if (e) e.enabled = true;
            if (player) player.transform.position = ppos;
            Object.DestroyImmediate(mat); fz.End();
        }
        for (int m = 0; m < ints.Length; m++)
        {
            int mi = m;
            Then(() => { foreach (var s in srs) SetFlash(s, float.IsNaN(ints[mi]) ? 0 : 1, float.IsNaN(ints[mi]) ? 0 : ints[mi]); }, 8);
            Then(() =>
            {
                for (int i = 0; i < srs.Count; i++)
                {
                    var cam = C.ZoomCamera(srs[i].bounds); var mask = new C.Mask(srs[i]);
                    var t = C.Shoot(cam, 240, 240);
                    vals[i, mi] = C.Measure(t, cam, srs[i], mask).inside;
                    Object.DestroyImmediate(t); Object.DestroyImmediate(cam.gameObject); mask.Free();
                }
            }, 1);
        }
        Then(() =>
        {
            var sb = new StringBuilder("[측정] #3 어두운 곳의 플래시 — 측정용 적 그림 3곳 · FlashAmount 1 · 그림 안 평균 밝기 (0~255)\n");
            sb.AppendLine("| 자리 | 플래시 없음 | 흰색 (Intensity 0) | Intensity 1 | Intensity 2 |\n|---|---|---|---|---|");
            for (int i = 0; i < SPOTS.Length; i++)
                sb.AppendLine($"| {SPOTS[i].label} | {vals[i, 0]:0} | {vals[i, 1]:0} | {vals[i, 2]:0} | **{vals[i, 3]:0}** |");
            sb.Append("        읽는 법: Sprite Lit은 Base Color에 조명을 곱한다. 흰색(1)도 어두운 곳에서는 회색이 된다. 1보다 큰 HDR 색을 주면 어두운 곳에서도 하얗다\n        ── 다음 ── Stop → 3단계 (직접) FlashColor Mode = HDR · 노멀 맵 노드");
            C.Save("m3", sb.ToString());
            C.Save("m3_dark", $"{vals[2, 1]:0},{vals[2, 3]:0}");
            End();
            Debug.Log(sb.ToString());
        }, 1);
        Run(End);
    }

    static Light2D MeasureLight() // 거리 감쇠가 없는 노멀 맵 입체감 측정용 점 조명 생성
    {
        var l = new GameObject("CG2 Measure Light") { hideFlags = HideFlags.DontSave }.AddComponent<Light2D>();
        l.lightType = Light2D.LightType.Point;
        var so = new SerializedObject(l);
        var p = so.FindProperty("m_ApplyToSortingLayers"); var ls = SortingLayer.layers;
        p.arraySize = ls.Length; for (int i = 0; i < ls.Length; i++) p.GetArrayElementAtIndex(i).intValue = ls[i].id;
        so.FindProperty("m_NormalMapQuality").intValue = (int)Light2D.NormalMapQuality.Accurate;
        so.FindProperty("m_NormalMapDistance").floatValue = 1f;
        so.FindProperty("m_ShadowsEnabled").boolValue = false;
        so.ApplyModifiedPropertiesWithoutUndo();
        l.pointLightInnerRadius = 9.9f; l.pointLightOuterRadius = 10f; l.intensity = 1f;
        return l;
    }

    static Vector2 Halves(Texture2D t, Camera cam, SpriteRenderer sr, C.Mask m) // 스프라이트 좌·우 절반 영역의 평균 휘도 측정
    {
        int w = t.width, h = t.height; float halfH = cam.orthographicSize; Vector2 c = cam.transform.position; var b = sr.bounds;
        var px = t.GetPixels32(); double l = 0, r = 0; int nl = 0, nr = 0;
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            float wx = c.x - halfH + (x + 0.5f) / w * 2 * halfH, wy = c.y - halfH + (y + 0.5f) / h * 2 * halfH;
            if (wx < b.min.x || wx > b.max.x || wy < b.min.y || wy > b.max.y) continue;
            if (!m.Inside((wx - b.min.x) / b.size.x, (wy - b.min.y) / b.size.y)) continue;
            if (wx < b.center.x) { l += C.Gray(px[y * w + x]); nl++; } else { r += C.Gray(px[y * w + x]); nr++; }
        }
        return new Vector2(nl > 0 ? (float)(l / nl) : 0, nr > 0 ? (float)(r / nr) : 0);
    }

    [MenuItem(C.MENU + "4-3. 측정 #4 — 바꾸기 전후 비용 · 노멀 맵 (Play 중)", priority = 43)]
    public static void Measure4() // 커스텀 셰이더 머티리얼 교체 전후 렌더링 비용 및 노멀 맵 반응 비교
    {
        if (NeedPlay("측정 #4")) return;
        var student = C.StudentMaterial();
        if (student == null) { Debug.LogWarning("[측정] #4 M_HitFlash가 없다 — 4-1"); return; }
        var fz = new Freeze();
        var def = C.DefaultMaterial();
        var all = new List<SpriteRenderer>(); var orig = new List<Material>();
        foreach (var s in Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None)) if (s.CompareTag("Enemy") || s.CompareTag("Player")) { all.Add(s); orig.Add(s.sharedMaterial); }
        var cost = new string[2];
        var feel = new float[2];
        SpriteRenderer dummy = null; Light2D ml = null;
        void End() // 원본 머티리얼 복구 및 임시 객체 제거
        {
            for (int i = 0; i < all.Count; i++) if (all[i]) all[i].sharedMaterial = orig[i];
            if (dummy) Object.DestroyImmediate(dummy.gameObject); if (ml) Object.DestroyImmediate(ml.gameObject);
            fz.End();
        }
        var mats = new[] { def, student };
        for (int k = 0; k < 2; k++)
        {
            int kk = k;
            Then(() => { foreach (var s in all) s.sharedMaterial = mats[kk]; }, 30);
            Then(() => cost[kk] = $"| {(kk == 0 ? "Sprite-Lit-Default (전)" : student.name + " (후)")} | {UnityStats.drawCalls} | {UnityStats.setPassCalls} |", 1);
        }
        var pos = new Vector3(-60, 60, 0);
        for (int k = 0; k < 2; k++)
        {
            int kk = k; Vector2 L = default;
            Then(() =>
            {
                if (dummy) Object.DestroyImmediate(dummy.gameObject);
                dummy = Dummy("CG2 Measure Sprite", pos, mats[kk], "Player");
                ml ??= MeasureLight();
                ml.transform.position = pos + new Vector3(-1.3f, 0.3f, 0);
            }, 8);
            Then(() => { var cam = C.ZoomCamera(dummy.bounds); var m = new C.Mask(dummy); var t = C.Shoot(cam, 240, 240); L = Halves(t, cam, dummy, m); Object.DestroyImmediate(t); Object.DestroyImmediate(cam.gameObject); m.Free(); ml.transform.position = pos + new Vector3(1.3f, 0.3f, 0); }, 8);
            Then(() => { var cam = C.ZoomCamera(dummy.bounds); var m = new C.Mask(dummy); var t = C.Shoot(cam, 240, 240); var R = Halves(t, cam, dummy, m); feel[kk] = ((L.x - L.y) - (R.x - R.y)) / 2f; Object.DestroyImmediate(t); Object.DestroyImmediate(cam.gameObject); m.Free(); }, 1);
        }
        Then(() =>
        {
            var sb = new StringBuilder("[측정] #4 머티리얼 바꾸기 전후 — 같은 프레임 · 게임 정지 · Player와 Enemy 전부\n| 머티리얼 | DrawCalls | SetPass |\n|---|---|---|\n");
            foreach (var c in cost) sb.AppendLine(c);
            sb.AppendLine("| 노멀 맵 반응 (7주차 입체감 점수 · 측정 조명 좌우) | 점수 |\n|---|---|");
            sb.AppendLine($"| Sprite-Lit-Default | {feel[0]:0.0} |");
            sb.AppendLine($"| {student.name} | **{feel[1]:0.0}** |");
            sb.Append(feel[1] < feel[0] * 0.5f
                ? "        ⚠ 입체감이 사라졌다 — 그래프에 _NormalMap → Sample Texture 2D(Type Normal) → Normal (Tangent Space) 연결\n"
                : "        ✓ 7주차 노멀 맵 반응이 그대로다\n");
            sb.Append("        ── 다음 ── Stop → 5단계 (직접) HitReceiver 고치기");
            C.Save("m4", sb.ToString()); C.Save("m4_feel", $"{feel[0]:0.0},{feel[1]:0.0}");
            End();
            Debug.Log(sb.ToString());
        }, 1);
        Run(End);
    }

    [MenuItem(C.MENU + "5-1. 측정 #5 — 피격 신호가 GPU 플래시로 (Play 중)", priority = 51)]
    public static void Measure5() // HitReceiver 피격 호출 시 _FlashAmount 변화 및 감쇠 시간 측정
    {
        if (NeedPlay("측정 #5")) return;
        var fz = new Freeze();
        SpriteRenderer target = null; Camera cam = null; C.Mask mask = null; Texture2D before = null, peak = null;
        var trace = new List<string>();
        float t0 = 0; int frames = 0; float peakAmount = 0, changed = 0;
        C.Region ra = default, rb = default;
        var mpb = new MaterialPropertyBlock();
        float Amount() { target.GetPropertyBlock(mpb); if (!mpb.isEmpty && mpb.HasFloat("_FlashAmount")) return mpb.GetFloat("_FlashAmount"); var sm = target.sharedMaterial; return sm != null && sm.HasProperty("_FlashAmount") ? sm.GetFloat("_FlashAmount") : 0; } // MPB 또는 머티리얼의 _FlashAmount 값 조회
        void End() { if (cam) Object.DestroyImmediate(cam.gameObject); mask?.Free(); fz.End(); } // 임시 촬영 카메라 및 마스크 정리
        Then(() =>
        {
            target = C.NearestEnemy();
            if (target == null) throw new Exception("화면에 적이 없다");
            cam = C.ZoomCamera(target.bounds); mask = new C.Mask(target);
            before = C.Shoot(cam, 320, 320);
            target.GetComponent<HitReceiver>().OnHit();
            peakAmount = Amount();
            peak = C.Shoot(cam, 320, 320);
            ra = C.Measure(before, cam, target, mask); rb = C.Measure(peak, cam, target, mask);
            changed = C.ChangedInside(before, peak, cam, target, mask);
        }, 3);
        Then(() =>
        {
            target.GetComponent<HitReceiver>().OnHit();
            t0 = Time.realtimeSinceStartup;
            EditorApplication.update += Watch;
        }, 1);
        void Watch() // 매 프레임 _FlashAmount 감쇠 추이 기록
        {
            if (!EditorApplication.isPlaying || target == null) { EditorApplication.update -= Watch; return; }
            frames++;
            float a = Amount();
            if (trace.Count < 12) trace.Add($"{a:0.00}");
            if (a <= 0.001f || frames > 300) { EditorApplication.update -= Watch; Finish(); }
        }
        void Finish() // 측정 결과 로그 저장 및 전후 비교 이미지 생성
        {
            float ms = (Time.realtimeSinceStartup - t0) * 1000f;
            bool returned = Amount() <= 0.001f;
            var a = ra; var b = rb;
            string m1 = C.Load("m1_changed");
            var sb = new StringBuilder("[측정] #5 피격 신호 → GPU 플래시 — 가장 가까운 적 · HitReceiver.OnHit()\n| 항목 | 값 |\n|---|---|\n");
            sb.AppendLine($"| 신호 직후 _FlashAmount | {peakAmount:0.00} |");
            sb.AppendLine($"| 그림 안 평균 밝기 맞기 전 → 직후 | {a.inside:0} → {b.inside:0} |");
            sb.AppendLine($"| 그림 안에서 30 이상 바뀐 픽셀 | **{changed:0.0}%**{(m1 != "" ? $" (측정 #1: {m1}%)" : "")} |");
            sb.AppendLine(returned
                ? $"| 게임이 멈춘 상태에서 0으로 돌아오기까지 | 약 {ms:0} ms · {frames}프레임 (프레임 수는 PC 속도에 따라 다르다) |"
                : $"| 게임이 멈춘 상태에서 0으로 돌아오기까지 | ⚠ 돌아오지 않는다 ({frames}프레임 동안 {Amount():0.00}) — 코루틴에 Time.unscaledDeltaTime |");
            C.Save("m5_returned", returned ? "1" : "0");
            sb.AppendLine($"| 프레임마다 _FlashAmount | {string.Join(" → ", trace)} |");
            sb.Append("        읽는 법: 스크립트는 숫자 하나(_FlashAmount)만 바꾼다. 색을 섞는 계산은 GPU가 픽셀마다 한다\n        ── 다음 ── 5-2");
            C.Save("m5", sb.ToString()); C.Save("m5_changed", changed.ToString("0.0")); C.Save("m5_peak", peakAmount.ToString("0.00"));
            var sheet = new Texture2D(640, 320, TextureFormat.RGBA32, false);
            sheet.SetPixels32(0, 0, 320, 320, before.GetPixels32()); sheet.SetPixels32(320, 0, 320, 320, peak.GetPixels32()); sheet.Apply();
            C.SavePng(sheet, C.CAPTURES + "/week10_hit_before_after.png");
            Object.DestroyImmediate(sheet);
            End();
            AssetDatabase.Refresh();
            Debug.Log(sb.ToString());
        }
        Run(End);
    }

    [MenuItem(C.MENU + "5-2. 측정 #6 — 적 20마리 · 값 넣는 방법별 비용 (Play 중)", priority = 52)]
    public static void Measure6() // 적 20마리 기준 머티리얼 공유, MPB, 머티리얼 복제별 렌더링 비용 비교
    {
        if (NeedPlay("측정 #6")) return;
        var student = C.StudentMaterial();
        if (student == null) { Debug.LogWarning("[측정] #6 M_HitFlash가 없다"); return; }
        var fz = new Freeze();
        var def = C.DefaultMaterial();
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(C.ENEMY_PREFAB);
        var crowd = new List<SpriteRenderer>();
        var hidden = new List<SpriteRenderer>();
        var lights = new List<Light2D>();
        var player = GameObject.FindWithTag("Player"); var ppos = player ? player.transform.position : Vector3.zero;
        int mats0 = Resources.FindObjectsOfTypeAll<Material>().Length;
        var created = new List<Material>();
        void End() // 더미 적·머티리얼 제거 및 숨긴 오브젝트 복원
        {
            foreach (var s in crowd) if (s) Object.DestroyImmediate(s.gameObject);
            foreach (var m in created) if (m) Object.DestroyImmediate(m);
            foreach (var s in hidden) if (s) s.enabled = true;
            foreach (var l in lights) if (l) l.enabled = true;
            if (player) player.transform.position = ppos;
            fz.End();
        }
        Then(() =>
        {
            if (player) player.transform.position = Vector3.zero;
            foreach (var s in Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None)) if (s.CompareTag("Enemy") && s.enabled) { s.enabled = false; hidden.Add(s); }
            foreach (var l in Object.FindObjectsByType<Light2D>(FindObjectsSortMode.None)) if (l.lightType != Light2D.LightType.Global && l.enabled) { l.enabled = false; lights.Add(l); }
            for (int i = 0; i < 20; i++)
            {
                var go = new GameObject("CG2 Measure Enemy") { hideFlags = HideFlags.DontSave };
                go.transform.position = new Vector3(-5f + (i / 4) * 2.5f, -3.75f + (i % 4) * 2.5f + ((i / 4) % 2) * 0.6f, 0);
                var s = go.AddComponent<SpriteRenderer>();
                s.sprite = prefab.GetComponent<SpriteRenderer>().sprite; s.sortingLayerName = "Entity";
                crowd.Add(s);
            }
        });
        var labels = new[] { "ⓐ Sprite-Lit-Default 공유", "ⓑ M_HitFlash 공유", "ⓒ 한 마리만 피격 중 (MaterialPropertyBlock)", "ⓓ 20마리 모두 MaterialPropertyBlock", "ⓔ 20마리 모두 .material 복제" };
        var rows = new string[labels.Length];
        for (int k = 0; k < labels.Length; k++)
        {
            int kk = k;
            Then(() =>
            {
                for (int i = 0; i < crowd.Count; i++)
                {
                    var s = crowd[i];
                    s.SetPropertyBlock(null);
                    s.sharedMaterial = kk == 0 ? def : student;
                    if (kk == 2 && i == 0) SetFlash(s, 1);
                    if (kk == 3) SetFlash(s, 0);
                    if (kk == 4) { var m = s.material; m.SetFloat("_FlashAmount", 0); created.Add(m); }
                }
            }, 30);
            Then(() => { int nm = Resources.FindObjectsOfTypeAll<Material>().Length; if (kk == 0) mats0 = nm; rows[kk] = $"| {labels[kk]} | {UnityStats.drawCalls} | {UnityStats.setPassCalls} | {GetSrpBatcherDrawCalls()} | {nm - mats0} |"; }, 1);
        }
        Then(() =>
        {
            var sb = new StringBuilder("[측정] #6 적 20마리 — 값 넣는 방법별 비용 · 방향 있는 조명 끔 · 게임 정지\n| 방법 | DrawCalls | SetPass | SRP Batcher 호출 | 새로 생긴 머티리얼 |\n|---|---|---|---|---|\n");
            foreach (var r in rows) sb.AppendLine(r);
            sb.Append("        읽는 법: .material은 렌더러마다 머티리얼을 복사한다. MaterialPropertyBlock은 복사 없이 값만 얹는다\n        ── 다음 ── 5-3");
            C.Save("m6", sb.ToString());
            End();
            Debug.Log(sb.ToString());
        }, 1);
        Run(End);
        Debug.Log("[측정] #6 시작 — 약 4초. Unity 창을 앞에 둔다.");
    }
}