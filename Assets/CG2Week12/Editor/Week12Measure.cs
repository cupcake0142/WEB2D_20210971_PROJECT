using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using Unity.Profiling;
using UnityEditor;
using UnityEngine;
using C = Week12Common;
using Object = UnityEngine.Object;

public static class Week12Measure
{
    class Step { public Func<bool> act; public int wait; } // 프레임 단위 조건부 실행 단계 구조체
    static readonly Queue<Step> _steps = new(); // 측정 작업 대기열
    static int _until; // 다음 단계 실행 목표 프레임
    static Action _onAbort; // 중단 시 복구 콜백
    static Health _guard; // 측정 중 플레이어 사망 방지용 체력 참조
    static bool _pausedByGame; // 측정 중 일시정지 해제 여부 플래그

    static void Run(Action onAbort, bool guardPlayer = true) // 프레임 단위 측정 루프 시작
    {
        _onAbort = onAbort;
        _guard = guardPlayer ? GameObject.FindWithTag("Player")?.GetComponent<Health>() : null;
        _until = Time.frameCount + 10;
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
    }

    static void Then(Action a, int wait = 1) => _steps.Enqueue(new Step { act = () => { a(); return true; }, wait = wait }); // 실행 대기열에 단발성 작업 추가
    static void Until(Func<bool> a, int wait = 1) => _steps.Enqueue(new Step { act = a, wait = wait }); // 조건이 참이 될 때까지 반복할 작업 추가
    static void Wait(float seconds) { float t0 = -1; Until(() => { if (t0 < 0) t0 = Time.time; return Time.time - t0 >= seconds; }); } // 지정 시간(초) 대기 작업 추가

    static void Tick() // 매 에디터 프레임마다 대기열 작업 순차 처리
    {
        if (!EditorApplication.isPlaying) { Halt(); _onAbort?.Invoke(); Debug.LogWarning("[측정] Play가 끝나 중단했다."); return; }
        if (_guard)
        {
            _guard.Heal(9999);
            if (Time.timeScale == 0 && !(GameManager.Instance != null && GameManager.Instance.IsGameOver)) { Time.timeScale = 1; _pausedByGame = true; }
        }
        if (Time.frameCount < _until) return;
        if (_steps.Count == 0) { Halt(); return; }
        var s = _steps.Peek();
        bool done;
        try { done = s.act(); }
        catch (Exception e) { Halt(); _onAbort?.Invoke(); Debug.LogException(e); return; }
        if (done) { _steps.Dequeue(); _until = Time.frameCount + s.wait; }
    }

    static void Halt() // 업데이트 구독 해제 및 일시정지 상태 복구
    {
        EditorApplication.update -= Tick; _steps.Clear(); _guard = null;
        if (_pausedByGame && EditorApplication.isPlaying)
        {
            var pause = Type.GetType("CG2Pause, Assembly-CSharp");
            var paused = pause?.GetProperty("IsPaused", BindingFlags.Static | BindingFlags.Public)?.GetValue(null);
            if (paused is bool b && b) Time.timeScale = 0;
        }
        _pausedByGame = false;
    }

    static bool NeedPlay(string title) // 플레이 모드 및 게임 오버 여부 확인
    {
        if (EditorApplication.isPlaying && _steps.Count == 0 && GameManager.Instance != null && GameManager.Instance.IsGameOver)
        {
            EditorUtility.DisplayDialog(title, "게임 오버 상태입니다(게임이 멈춰 있다).\nStop → Play 후 바로 실행하세요.", "확인");
            return true;
        }
        if (EditorApplication.isPlaying && _steps.Count == 0) return false;
        EditorUtility.DisplayDialog(title, _steps.Count > 0 ? "측정이 이미 진행 중입니다." : "Play 중에 실행하세요.", "확인");
        return true;
    }

    static ObjectPool SpawnerPool() { var sp = Object.FindAnyObjectByType<EnemySpawner>(); return sp ? sp.GetComponent<ObjectPool>() : null; } // 적 스포너의 오브젝트 풀 컴포넌트 조회

    [MenuItem(C.MENU + "1-3. 측정 #1 — 마법진이 돌고 숨 쉴까 (Play 중)", priority = 13)]
    public static void Measure1() // 마법진 셰이더의 회전 속도 및 맥동 주기 측정
    {
        if (NeedPlay("측정 #1")) return;
        var mat = AssetDatabase.LoadAssetAtPath<Material>(C.MATERIAL);
        if (mat == null) { Debug.LogWarning("[측정] #1 M_MagicCircle이 없다 — 1-1"); return; }
        float R = mat.GetFloat("_RingRadius"), speed = mat.GetFloat("_Speed"), pulse = mat.GetFloat("_PulseSpeed");
        int k = Mathf.Max(1, Mathf.RoundToInt(mat.GetFloat("_Spokes")));
        GameObject go = null; Camera cam = null;
        const int px = 128; float half = px / 2f;
        var samples = new List<(float t, float ang, float lum)>();
        float prevAng = float.NaN, unwrap = 0;
        void End() { if (cam) Object.DestroyImmediate(cam.gameObject); if (go) Object.DestroyImmediate(go); } // 측정용 프로브 및 카메라 정리
        Then(() =>
        {
            go = new GameObject("CG2 Circle Probe") { hideFlags = HideFlags.DontSave };
            go.transform.position = C.STAGE; go.transform.localScale = Vector3.one * 4;
            var sr = go.AddComponent<SpriteRenderer>(); sr.sprite = C.WhiteSprite(); sr.sharedMaterial = mat; sr.sortingLayerName = "FX";
            cam = C.Cam(C.STAGE, 2f);
        });
        float t0 = -1;
        Until(() =>
        {
            if (t0 < 0) t0 = Time.time;
            var shot = C.Shoot(cam, px, px); var p = shot.GetPixels32(); Object.DestroyImmediate(shot);
            double re = 0, im = 0, lum = 0;
            for (int i = 0; i < 360; i++)
            {
                float a = i * Mathf.Deg2Rad;
                int x = Mathf.Clamp((int)(half + Mathf.Cos(a) * R * half), 0, px - 1), y = Mathf.Clamp((int)(half + Mathf.Sin(a) * R * half), 0, px - 1);
                float g = Mathf.GammaToLinearSpace(C.Gray(p[y * px + x]) / 255f);
                re += g * Math.Cos(k * a); im += g * Math.Sin(k * a); lum += g;
            }
            float ang = (float)(Math.Atan2(im, re) / k * Mathf.Rad2Deg);
            if (!float.IsNaN(prevAng)) { float d = ang - prevAng; float per = 360f / k; while (d > per / 2) d -= per; while (d < -per / 2) d += per; unwrap += d; }
            prevAng = ang;
            samples.Add((Time.time - t0, unwrap, (float)(lum / 360)));
            return Time.time - t0 >= 4.5f;
        });
        Then(() =>
        {
            End();
            int n = samples.Count;
            double st = samples.Sum(s => s.t), sa = samples.Sum(s => s.ang), stt = samples.Sum(s => s.t * s.t), sta = samples.Sum(s => s.t * s.ang);
            double slope = (n * sta - st * sa) / (n * stt - st * st);
            float want = speed * Mathf.Rad2Deg;
            float mean = samples.Average(s => s.lum), span = samples.Max(s => s.lum) - samples.Min(s => s.lum);
            float upTh = mean + span * 0.25f, downTh = mean - span * 0.25f;
            var ups = new List<float>(); bool armed = false;
            for (int i = 0; i < n; i++)
            {
                if (samples[i].lum <= downTh) armed = true;
                else if (armed && samples[i].lum >= upTh) { ups.Add(samples[i].t); armed = false; }
            }
            float period = ups.Count >= 2 ? (ups[ups.Count - 1] - ups[0]) / (ups.Count - 1) : float.NaN;
            float wantPeriod = pulse > 0 ? 2 * Mathf.PI / pulse : float.NaN;
            float lo = samples.Min(s => s.lum), hi = samples.Max(s => s.lum);
            bool rotOk = Mathf.Abs((float)Math.Abs(slope) - want) < Mathf.Max(2f, want * 0.05f);
            bool pulseOk = !float.IsNaN(period) && Mathf.Abs(period - wantPeriod) < 0.15f;
            var sb = new StringBuilder("[측정] #1 마법진 — 측정 무대 · 4.5초 동안 매 프레임 · 링 위 360점의 밝기\n");
            sb.AppendLine("| 항목 | 측정 | 머티리얼 값으로 계산 | 판정 |\n|---|---|---|---|");
            sb.AppendLine($"| 회전 속도 | {Math.Abs(slope):0.0}°/초 ({(slope > 0 ? "반시계" : "시계")} 방향) | Speed {speed} 라디안/초 × 57.3 = {want:0.0}°/초 | {(rotOk ? "✓" : "⚠ Rotate의 Rotation ← Time × Speed 확인")} |");
            sb.AppendLine($"| 맥동 주기 | {(float.IsNaN(period) ? "—" : period.ToString("0.00") + "초")} | 2π ÷ PulseSpeed {pulse} = {wantPeriod:0.00}초 | {(pulseOk ? "✓" : "⚠ Time × PulseSpeed → Sine → Remap → Alpha에 곱했나")} |");
            sb.AppendLine($"| 가장 어두울 때 ÷ 가장 밝을 때 | {(hi > 0 ? lo / hi : 0):0.00} | Remap Out Min 0.4 ÷ 1 = 0.40 | ℹ |");
            sb.AppendLine($"| 표본 | {n}프레임 · 평균 {4.5f / Mathf.Max(1, n) * 1000:0} ms 간격 | | |");
            sb.AppendLine($"| 그림으로 만들었다면 | 512 × 512 RGBA 한 장 = 512 × 512 × 4 = 1,048,576바이트(1 MB) · 한 마디 회전(1/{k}바퀴 = {360f / k / Mathf.Max(0.01f, want):0.00}초)을 60 fps로 = {Mathf.RoundToInt(360f / k / Mathf.Max(0.01f, want) * 60)}장 ≈ {Mathf.RoundToInt(360f / k / Mathf.Max(0.01f, want) * 60)} MB | 셰이더: 무늬 그림 0장 | ℹ 계산값 |");
            sb.Append("        읽는 법: 각도가 시간에 정비례로 커지면 일정한 속도로 도는 것이다. 밝기가 같은 간격으로 오르내리면 맥동이다\n        ── 다음 ── Stop → 2-1");
            C.Save("m1", sb.ToString()); C.Save("m1_ok", rotOk && pulseOk ? "1" : "0");
            if (rotOk && pulseOk) Debug.Log(sb.ToString()); else Debug.LogWarning(sb.ToString());
        });
        Run(End);
    }

    class Shot { public GameObject go; public TrailRenderer tr; public Rigidbody2D rb; public float fired = -1, retired = -1, gone = -1; public float maxSeg; public bool reused; } // 발사체 궤적 추적 데이터 구조체

    static Texture2D PlotTrails(List<Shot> shots, Vector3 center, Shot bad) // 활성 발사체 궤적 정점을 2D 텍스처로 시각화
    {
        const int px = 240; const float half = 6f;
        var t = new Texture2D(px, px, TextureFormat.RGBA32, false);
        var fill = new Color32[px * px]; for (int i = 0; i < fill.Length; i++) fill[i] = new Color32(0, 0, 0, 255);
        var pos = new Vector3[256];
        Vector2Int P(Vector3 w) => new Vector2Int(Mathf.RoundToInt((w.x - center.x + half) / (2 * half) * px), Mathf.RoundToInt((w.y - center.y + half) / (2 * half) * px)); // 월드 좌표를 이미지 픽셀 좌표로 변환
        void Dot(int x, int y, Color32 c) { for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) { int xx = x + dx, yy = y + dy; if (xx >= 0 && yy >= 0 && xx < px && yy < px) fill[yy * px + xx] = c; } } // 픽셀 좌표에 3x3 점 그리기
        foreach (var s in shots)
        {
            if (s.gone >= 0 || !s.go.activeInHierarchy) continue;
            var col = s == bad ? new Color32(255, 60, 40, 255) : new Color32(255, 220, 90, 255);
            int c = s.tr.GetPositions(pos);
            for (int i = 1; i < c; i++)
            {
                var a = P(pos[i - 1]); var b = P(pos[i]);
                int steps = Mathf.Max(1, Mathf.Max(Mathf.Abs(b.x - a.x), Mathf.Abs(b.y - a.y)));
                for (int k = 0; k <= steps; k++) Dot(a.x + (b.x - a.x) * k / steps, a.y + (b.y - a.y) * k / steps, col);
            }
        }
        var pc = P(center); Dot(pc.x, pc.y, new Color32(80, 200, 255, 255));
        t.SetPixels32(fill); t.Apply();
        return t;
    }

    [MenuItem(C.MENU + "4-1. 측정 #4 — 총알 꼬리가 바르게 그려질까 (Play 중)", priority = 41)]
    public static void Measure4() // 풀링된 발사체 재사용 시 TrailRenderer 초기화 및 잔존 시간 검증
    {
        if (NeedPlay("측정 #4")) return;
        var weapon = Object.FindAnyObjectByType<WeaponController>();
        var pool = weapon ? weapon.GetComponent<ObjectPool>() : null;
        var player = GameObject.FindWithTag("Player");
        if (pool == null || player == null) { Debug.LogWarning("[측정] #4 WeaponController의 풀이 아직 없다 — Play 직후면 1초 뒤 다시"); return; }
        var prefabTrail = AssetDatabase.LoadAssetAtPath<GameObject>(C.PROJECTILE_PREFAB).GetComponent<TrailRenderer>();
        if (prefabTrail == null) { Debug.LogWarning("[측정] #4 Projectile 프리팹에 Trail Renderer가 없다 — (직접) Add Component → Trail Renderer · Stop → 다시 Play"); return; }
        var shots = new List<Shot>(); var seen = new HashSet<GameObject>();
        int fired = 0; float last = -1; const int N = 30;
        Texture2D worst = null; float worstSeg = 0;
        void End() { if (worst) Object.DestroyImmediate(worst); weapon.enabled = true; } // 임시 텍스처 정리 및 무기 제어 복구
        Then(() => weapon.enabled = false);
        Until(() =>
        {
            float now = Time.time;
            if (fired < N && now - last >= 0.12f)
            {
                last = now;
                var go = pool.Get();
                if (go != null)
                {
                    go.transform.position = player.transform.position;
                    float a = fired * 37f * Mathf.Deg2Rad;
                    go.GetComponent<Projectile>().Init(new Vector2(Mathf.Cos(a), Mathf.Sin(a)), 9f, 0f, 4f, pool);
                    var s = new Shot { go = go, tr = go.GetComponent<TrailRenderer>(), rb = go.GetComponent<Rigidbody2D>(), fired = now, reused = !seen.Add(go) };
                    foreach (var o in shots) if (o.go == go && o.gone < 0) o.gone = now;
                    shots.Add(s); fired++;
                }
            }
            var pos = new Vector3[256];
            foreach (var s in shots)
            {
                if (s.gone >= 0) continue;
                bool active = s.go.activeInHierarchy;
                if (s.retired < 0 && (!active || s.rb.linearVelocity.sqrMagnitude < 0.01f) && now > s.fired) s.retired = now;
                if (!active || (s.retired >= 0 && s.tr.positionCount == 0)) { if (s.retired >= 0) s.gone = now; continue; }
                int c = s.tr.GetPositions(pos);
                for (int i = 1; i < c; i++)
                {
                    float d = Vector3.Distance(pos[i], pos[i - 1]);
                    if (d > s.maxSeg) s.maxSeg = d;
                    if (d > worstSeg && d > 1f) { worstSeg = d; if (worst) Object.DestroyImmediate(worst); worst = PlotTrails(shots, player.transform.position, s); }
                }
            }
            return fired >= N && shots.All(s => s.gone >= 0 || now - s.fired > 2f);
        });
        Then(() =>
        {
            var mine = shots.Where(s => s.retired >= 0).ToList();
            int longLines = mine.Count(s => s.maxSeg > 1f);
            int reusedN = mine.Count(s => s.reused);
            float linger = mine.Where(s => s.gone >= 0).Select(s => (s.gone - s.retired) * 1000f).DefaultIfEmpty(0).Average();
            float maxSeg = mine.Select(s => s.maxSeg).DefaultIfEmpty(0).Max();
            bool clearOk = longLines == 0, fadeOk = linger >= prefabTrail.time * 1000f * 0.6f;
            var sb = new StringBuilder($"[측정] #4 총알 꼬리 — 플레이어 자리에서 0.12초마다 {N}발 · 방향 37°씩 · 사거리 4 · 무기 풀 20개를 돌려 쓴다\n");
            sb.AppendLine("| 항목 | 값 | 정상 | 판정 |\n|---|---|---|---|");
            sb.AppendLine($"| 쏜 발사체 · 그중 재사용 | {mine.Count}발 · {reusedN}발 | | ℹ 풀이라 같은 오브젝트가 다시 나간다 |");
            sb.AppendLine($"| 꼬리에 1유닛보다 긴 한 칸이 생긴 발사체 | {longLines}발 | 0발 (한 프레임 이동 ≈ 9 × 0.02 = 0.18) | {(clearOk ? "✓" : "⚠ 지난번 사라진 자리에서 새 자리까지 선이 그어졌다 — Init에서 Clear()")} |");
            sb.AppendLine($"| 가장 긴 한 칸 | {maxSeg:0.00}유닛 | 0.18 안팎 | |");
            sb.AppendLine($"| 사라진 뒤 꼬리가 남은 시간 (평균) | {linger:0} ms | Trail Time {prefabTrail.time * 1000:0} ms 안팎 | {(fadeOk ? "✓ 꼬리가 줄어들며 끝난다" : "⚠ 몸과 함께 꼬리도 한 번에 사라진다 — emitting = false 후 time초 뒤 Return")} |");
            if (worst) { C.SavePng(worst, C.CAPTURES + "/week12_trail_long_line.png"); AssetDatabase.ImportAsset(C.CAPTURES + "/week12_trail_long_line.png"); sb.AppendLine($"        그림: {C.CAPTURES}/week12_trail_long_line.png (가장 긴 선이 생긴 순간 · 꼬리가 기억하는 점만 · 플레이어(파랑) 중심 12 × 12유닛 · 문제의 꼬리 빨강)"); }
            sb.Append("        읽는 법: 꼬리는 지나온 자리를 점으로 기억한다. 풀에서 다시 나온 총알은 '순간 이동'을 했으니 그 점들을 지워야 한다\n        ── 다음 ── " + (clearOk && fadeOk ? "Stop → (직접) EnemyAI 불씨 · 폭발 코드 → 4-2" : "Stop → (직접) Projectile.cs 고치기 → Play → 4-1 다시"));
            C.Save("m4", sb.ToString()); C.Save("m4_ok", clearOk && fadeOk ? "1" : "0");
            End();
            if (clearOk && fadeOk) Debug.Log(sb.ToString()); else Debug.LogWarning(sb.ToString());
        });
        Run(End);
    }

    static int CountExplosions(out int particles) // 현재 씬에 활성화된 FX_Explosion 루트 개수 및 총 파티클 수 집계
    {
        int n = 0; particles = 0;
        foreach (var ps in Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None))
        {
            if (!ps.name.StartsWith("FX_Explosion") || ps.transform.parent != null && ps.transform.parent.name.StartsWith("FX_Explosion")) continue;
            n++;
            foreach (var c in ps.GetComponentsInChildren<ParticleSystem>()) particles += c.particleCount;
        }
        return n;
    }

    [MenuItem(C.MENU + "4-3. 측정 #5 — 타고 · 불씨 날리고 · 터질까 (Play 중)", priority = 43)]
    public static void Measure5() // 적 사망 시 디졸브, 불씨 방출 및 0.8초 후 폭발 생성 타이밍 검증
    {
        if (NeedPlay("측정 #5")) return;
        var enemyPool = SpawnerPool();
        var spawner = Object.FindAnyObjectByType<EnemySpawner>();
        if (enemyPool == null) { Debug.LogWarning("[측정] #5 스포너 풀이 아직 없다 — 1초 뒤 다시"); return; }
        var spawn = typeof(EnemySpawner).GetMethod("Spawn", BindingFlags.Instance | BindingFlags.NonPublic);
        Health target = null; SpriteRenderer sr = null; ParticleSystem embers = null;
        var rows = new List<(float ms, float amount, int embers, int fx, int fxParticles)>();
        float t0 = 0; float burstAt = -1; int maxEmbers = 0, maxFx = 0, maxFxP = 0;
        int created10 = 0, alive10 = 0; var ids = new HashSet<ParticleSystem>();
        var weapon = Object.FindAnyObjectByType<WeaponController>();
        void End() { if (weapon) weapon.enabled = true; } // 무기 자동 발사 복구
        Then(() =>
        {
            if (weapon) weapon.enabled = false;
        });
        float tq = -1;
        Until(() => { if (tq < 0) tq = Time.time; return Time.time - tq >= 2f && (CountExplosions(out _) == 0 || Time.time - tq >= 5f); });
        Then(() =>
        {
            foreach (var h in enemyPool.GetComponentsInChildren<Health>()) if (h.gameObject.activeInHierarchy && !h.IsDead) { target = h; break; }
            if (target == null) { spawn.Invoke(spawner, null); }
        });
        Then(() =>
        {
            if (target == null) foreach (var h in enemyPool.GetComponentsInChildren<Health>()) if (h.gameObject.activeInHierarchy && !h.IsDead) { target = h; break; }
            if (target == null) throw new Exception("풀에서 나온 적이 없다 — 2~3초 뒤 다시");
            sr = target.GetComponent<SpriteRenderer>();
            embers = target.GetComponentInChildren<ParticleSystem>(true);
            CountExplosions(out _);
            foreach (var ps in Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Include, FindObjectsSortMode.None)) if (ps.name.StartsWith("FX_Explosion")) ids.Add(ps);
            target.TakeDamage(target.MaxHp);
            t0 = Time.time;
        });
        Until(() =>
        {
            float ms = (Time.time - t0) * 1000;
            var m = sr ? sr.sharedMaterial : null;
            float amount = m != null && m.HasProperty("_DissolveAmount") ? m.GetFloat("_DissolveAmount") : float.NaN;
            int e = embers != null && embers.gameObject.activeInHierarchy ? embers.particleCount : 0;
            int fx = CountExplosions(out int fxp);
            if (fx > 0 && burstAt < 0) burstAt = ms;
            maxEmbers = Mathf.Max(maxEmbers, e); maxFx = Mathf.Max(maxFx, fx); maxFxP = Mathf.Max(maxFxP, fxp);
            rows.Add((ms, target.gameObject.activeInHierarchy ? amount : 1, e, fx, fxp));
            return ms > 2800;
        });
        Then(() =>
        {
            for (int i = 0; i < 10; i++) spawn.Invoke(spawner, null);
        }, 2);
        Then(() =>
        {
            int k = 0;
            foreach (var h in enemyPool.GetComponentsInChildren<Health>()) if (h.gameObject.activeInHierarchy && !h.IsDead && k < 10) { h.TakeDamage(h.MaxHp); k++; }
            t0 = Time.time;
        });
        Until(() => Time.time - t0 > 1.2f);
        Then(() =>
        {
            foreach (var ps in Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Include, FindObjectsSortMode.None)) if (ps.name.StartsWith("FX_Explosion") && ps.transform.parent?.name.StartsWith("FX_Explosion") != true && ids.Add(ps)) created10++;
        });
        Until(() => Time.time - t0 > 3.2f);
        Then(() =>
        {
            alive10 = CountExplosions(out _);
            End();
            var sb = new StringBuilder("[측정] #5 사망 연출 — 풀에서 나온 적 1마리 · Health.TakeDamage(최대 체력) · 게임 진행 중\n");
            sb.AppendLine("| 시간 | _DissolveAmount | 불씨 파티클 | 폭발 오브젝트 | 폭발 파티클 |\n|---|---|---|---|---|");
            foreach (var want in new[] { 0f, 200, 400, 700, 850, 1000, 1500, 2500 })
            {
                var r = rows.OrderBy(x => Mathf.Abs(x.ms - want)).First();
                sb.AppendLine($"| {r.ms:0} ms | {(float.IsNaN(r.amount) ? "—" : r.amount.ToString("0.00"))} | {r.embers} | {r.fx} | {r.fxParticles} |");
            }
            bool embersOk = maxEmbers >= 10, burstOk = burstAt >= 600 && burstAt <= 1100;
            sb.AppendLine($"| 판정 | {(embersOk ? "✓" : "⚠")} 타는 동안 불씨 최대 {maxEmbers}개 · {(burstOk ? "✓" : "⚠")} 폭발 시작 {(burstAt < 0 ? "없음" : burstAt.ToString("0") + " ms")} (소멸 0.8초 끝) · 폭발 파티클 최대 {maxFxP}개 | | | |");
            sb.AppendLine($"| 10마리를 한 번에 | 새로 만든 폭발 오브젝트 {created10}개 · 2초 뒤 남은 폭발 {alive10}개 (죽을 때마다 Instantiate · 끝나면 Destroy) | | | |");
            sb.Append("        읽는 법: 진행도 0 → 1 동안 불씨가 날리고, 1이 되는 순간(약 800 ms) 폭발이 터진다. 폭발은 1.6초 뒤 스스로 사라진다\n");
            sb.Append(embersOk && burstOk ? "        ── 다음 ── Stop → Play → 5-1 측정 #6 (폭발을 내는 비용)" : "        ── 다음 ── Stop → EnemyAI(불씨 Play · deathFx Instantiate) · 4-2 확인 → Play → 4-3 다시");
            C.Save("m5", sb.ToString()); C.Save("m5_ok", embersOk && burstOk ? "1" : "0");
            if (embersOk && burstOk) Debug.Log(sb.ToString()); else Debug.LogWarning(sb.ToString());
        });
        Run(End);
    }

    class Mode // 벤치마크 조건별 측정 통계 저장 클래스
    {
        public string name; public bool mistake, spawns = true; // 모드 이름, 흔한 실수 여부, 폭발 생성 여부
        public int made, frames, spawnFrames, maxFx, maxParticles, gcCount; // 생성 수, 프레임 수, 동시 최대 파티클 및 GC 횟수
        public double spawnGc, spawnMs, spawnMsMax, loopGc, loopMs, loopMsMax, dtSum, dtMax; // 구간별 GC 할당량(바이트) 및 소요 시간(ms)
    }

    const string SPAWN = "CG2 Spawn FX"; // 프로파일러 샘플 검색 이름

    static bool ReadFrame(int frame, out double loopGc, out double loopMs, out double spawnGc, out double spawnMs) // 프로파일러 프레임 데이터에서 PlayerLoop 및 스폰 구간 비용 추출
    {
        loopGc = loopMs = spawnGc = spawnMs = 0;
        using var view = UnityEditorInternal.ProfilerDriver.GetHierarchyFrameDataView(frame, 0, UnityEditor.Profiling.HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName, UnityEditor.Profiling.HierarchyFrameDataView.columnGcMemory, false);
        if (view == null || !view.valid) return false;
        var kids = new List<int>(); view.GetItemChildren(view.GetRootItemID(), kids);
        foreach (var k in kids)
        {
            if (view.GetItemName(k) != "PlayerLoop") continue;
            loopGc = view.GetItemColumnDataAsFloat(k, UnityEditor.Profiling.HierarchyFrameDataView.columnGcMemory);
            loopMs = view.GetItemColumnDataAsFloat(k, UnityEditor.Profiling.HierarchyFrameDataView.columnTotalTime);
            var stack = new Stack<int>(); stack.Push(k); var tmp = new List<int>();
            while (stack.Count > 0)
            {
                int id = stack.Pop();
                if (view.GetItemName(id) == SPAWN)
                {
                    spawnGc += view.GetItemColumnDataAsFloat(id, UnityEditor.Profiling.HierarchyFrameDataView.columnGcMemory);
                    spawnMs += view.GetItemColumnDataAsFloat(id, UnityEditor.Profiling.HierarchyFrameDataView.columnTotalTime);
                    continue;
                }
                tmp.Clear(); view.GetItemChildren(id, tmp); foreach (var c in tmp) stack.Push(c);
            }
        }
        return true;
    }

    [MenuItem(C.MENU + "5-1. 측정 #6 — 폭발을 내는 비용 · 흔한 실수 (Play 중 · Profiler)", priority = 51)]
    public static void Measure6() // 프로파일러 기반 폭발 생성 방식별 CPU 시간 및 GC 할당량 비교
    {
        if (NeedPlay("측정 #6")) return;
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(C.EXPLOSION)?.GetComponent<ParticleSystem>();
        if (prefab == null) { Debug.LogWarning("[측정] #6 FX_Explosion이 필요하다 — 3단계 먼저"); return; }
        var player = GameObject.FindWithTag("Player").transform;
        var modes = new[]
        {
            new Mode { name = "게임만 (폭발 없음)", spawns = false },
            new Mode { name = "Ⓐ Instantiate · Destroy" },
            new Mode { name = "Ⓑ Ⓐ + 매번 GetComponentsInChildren (흔한 실수)", mistake = true },
        };
        var rnd = new System.Random(5);
        var offsets = new Vector3[150];
        for (int i = 0; i < offsets.Length; i++) offsets[i] = new Vector3((float)rnd.NextDouble() * 12 - 6, (float)rnd.NextDouble() * 12 - 6, 0);
        var live = new List<ParticleSystem>(512); var kids = new List<ParticleSystem>(8);
        Mode cur = null; CG2FxBench bench = null; int gc0 = 0, nextFrame = -1, lastSpawn = -1;
        bool prevDriver = UnityEditorInternal.ProfilerDriver.enabled, prevProf = UnityEngine.Profiling.Profiler.enabled, finished = false;
        var weapon = Object.FindAnyObjectByType<WeaponController>();
        void End() // 벤치마크 오브젝트 정리 및 프로파일러 프레임 선택 복구
        {
            if (bench) Object.Destroy(bench.gameObject);
            if (weapon) weapon.enabled = true;
            UnityEngine.Profiling.Profiler.enabled = prevProf;
            if (!finished) { UnityEditorInternal.ProfilerDriver.enabled = prevDriver; return; }
            var pw = EditorWindow.GetWindow<ProfilerWindow>();
            var setRec = typeof(ProfilerWindow).GetMethod("SetRecordingEnabled", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (setRec != null) setRec.Invoke(pw, new object[] { false });
            UnityEditorInternal.ProfilerDriver.enabled = false;
            if (lastSpawn >= 0) pw.selectedFrameIndex = lastSpawn;
            pw.Repaint();
        }
        void Drain() // 누적된 프로파일러 프레임 데이터를 순차적으로 읽어 통계 반영
        {
            if (cur == null) return;
            int last = UnityEditorInternal.ProfilerDriver.lastFrameIndex;
            if (nextFrame < 0) nextFrame = last;
            for (; nextFrame <= last - 1; nextFrame++)
            {
                if (!ReadFrame(nextFrame, out var lg, out var lm, out var sg, out var sm)) continue;
                cur.frames++; cur.loopGc += lg; cur.loopMs += lm; if (lm > cur.loopMsMax) cur.loopMsMax = lm;
                if (sm > 0) { lastSpawn = nextFrame; cur.spawnFrames++; cur.spawnGc += sg; cur.spawnMs += sm; if (sm > cur.spawnMsMax) cur.spawnMsMax = sm; }
            }
            double dt = Time.unscaledDeltaTime; cur.dtSum += dt; if (dt > cur.dtMax) cur.dtMax = dt;
            int fx = 0, parts = 0;
            for (int i = live.Count - 1; i >= 0; i--)
            {
                var ps = live[i];
                if (ps == null || !ps.gameObject.activeInHierarchy) { live.RemoveAt(i); continue; }
                fx++; ps.GetComponentsInChildren(kids); for (int k = 0; k < kids.Count; k++) parts += kids[k].particleCount;
            }
            if (fx > cur.maxFx) cur.maxFx = fx; if (parts > cur.maxParticles) cur.maxParticles = parts;
        }
        Then(() =>
        {
            if (weapon) weapon.enabled = false;
            UnityEditorInternal.ProfilerDriver.ClearAllFrames();
            UnityEditorInternal.ProfilerDriver.profileEditor = false;
            UnityEngine.Profiling.Profiler.enabled = true; UnityEditorInternal.ProfilerDriver.enabled = true;
        }, 5);
        float tq = -1;
        Until(() => { if (tq < 0) tq = Time.time; return Time.time - tq >= 2f && (CountExplosions(out _) == 0 || Time.time - tq >= 5f); });
        for (int mi = 0; mi < modes.Length; mi++)
        {
            var md = modes[mi];
            Then(() =>
            {
                cur = md; nextFrame = -1; gc0 = GC.CollectionCount(0);
                var go = new GameObject("CG2 FX Bench") { hideFlags = HideFlags.DontSave };
                go.transform.position = player.position;
                bench = go.AddComponent<CG2FxBench>();
                bench.offsets = offsets;
                if (!md.spawns) bench.done = true;
                else if (!md.mistake) bench.spawn = pos => { var ps = Object.Instantiate(prefab, pos, Quaternion.identity); md.made++; live.Add(ps); return ps; };
                else bench.spawn = pos =>
                {
                    var ps = Object.Instantiate(prefab, pos, Quaternion.identity); md.made++;
                    var all = ps.GetComponentsInChildren<ParticleSystem>();
                    live.Add(all[0]); return ps;
                };
            });
            float t0 = -1;
            Until(() => { if (t0 < 0) t0 = Time.time; Drain(); return bench.done && Time.time - t0 >= (md.spawns ? 6.5f : 4.5f); });
            Then(() =>
            {
                Drain();
                cur.gcCount = GC.CollectionCount(0) - gc0;
                Object.Destroy(bench.gameObject); bench = null; cur = null;
            });
        }
        Then(() =>
        {
            finished = true; End();
            var sb = new StringBuilder("[측정] #6 같은 폭발 150개씩 — 0.3초마다 10개 × 15번 · 같은 자리 순서 · 무기 끔 · Profiler 기록(PlayerLoop) · 에디터 Play\n");
            sb.AppendLine("① 폭발 10개를 내는 구간 'CG2 Spawn FX' (Profiler → CPU Usage → Hierarchy에서 같은 이름)");
            sb.AppendLine("| 방식 | 새로 만든 오브젝트 | 한 번에 GC Alloc | 한 번에 걸린 시간 평균 · 최대 | 동시 최대 폭발 · 파티클 |\n|---|---|---|---|---|");
            foreach (var md in modes.Skip(1))
                sb.AppendLine($"| {md.name} | {md.made} | {md.spawnGc / Math.Max(1, md.spawnFrames):0} B | {md.spawnMs / Math.Max(1, md.spawnFrames):0.00} · {md.spawnMsMax:0.00} ms | {md.maxFx} · {md.maxParticles} |");
            sb.AppendLine("② 게임 전체 (PlayerLoop · 한 프레임 평균)");
            sb.AppendLine("| 방식 | GC Alloc | CPU 시간 평균 · 최대 | FPS 평균 · 최저 | GC 실행 (에디터 포함) |\n|---|---|---|---|---|");
            foreach (var md in modes)
                sb.AppendLine($"| {md.name} | {md.loopGc / Math.Max(1, md.frames) / 1024:0.00} KB ({md.frames}프레임) | {md.loopMs / Math.Max(1, md.frames):0.00} · {md.loopMsMax:0.00} ms | {md.frames / Math.Max(0.001, md.dtSum):0} · {1 / Math.Max(0.0001, md.dtMax):0} | {md.gcCount}번 |");
            var g = modes[0]; var a = modes[1]; var b = modes[2];
            double aMs = a.spawnMs / Math.Max(1, a.spawnFrames);
            double aGc = a.spawnGc / Math.Max(1, a.spawnFrames), bGc = b.spawnGc / Math.Max(1, b.spawnFrames);
            double budget = aMs / 16.67 * 100;
            bool hundred = a.maxParticles >= 100, all = a.made == 150 && b.made == 150, mistake = bGc > aGc, measured = a.spawnFrames > 0 && b.spawnFrames > 0;
            bool ok = hundred && all && mistake && measured;
            sb.AppendLine($"| 판정 | {(hundred ? "✓" : "⚠")} 동시 파티클 100개 이상 · {(all ? "✓" : "⚠")} 방식마다 폭발 150개 · ℹ 폭발 10개를 만드는 데 {aMs:0.00} ms (60 fps 한 프레임의 {budget:0}%) · {(mistake ? "✓" : "⚠")} 흔한 실수 Ⓑ GC Alloc {aGc:0} → {bGc:0} B | | | |");
            sb.Append($"        읽는 법: ①이 '폭발을 내는 순간'의 값이다. Instantiate는 오브젝트 · 컴포넌트를 통째로 만들어 시간이 든다. 같은 일에 배열을 새로 만드는 코드(Ⓑ)를 더하면 GC Alloc가 늘고, 쌓이면 GC가 돌아 한 프레임이 길어진다. ②의 '게임만' {g.loopGc / Math.Max(1, g.frames) / 1024:0.00} KB는 폭발과 상관없는 할당이다\n        ── 다음 ── Profiler 기록은 멈춰 두었고 폭발 프레임({lastSpawn})이 골라져 있다 → CPU Usage · Hierarchy에서 'CG2 Spawn FX' 검색 (다른 프레임을 눌렀다면 그래프의 뾰족한 곳을 다시 클릭) → Stop → 5-2 체크포인트");
            C.Save("m6", sb.ToString()); C.Save("m6_ok", ok ? "1" : "0");
            if (ok) Debug.Log(sb.ToString()); else Debug.LogWarning(sb.ToString());
        });
        Run(End);
    }
}