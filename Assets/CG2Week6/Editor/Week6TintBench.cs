using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class Week6TintBench
{
    const int COUNT = 100; // 벤치마크용 스프라이트 생성 개수
    const int SETTLE = 20; // 측정 전 대기 프레임 수
    const string ROOT = "CG2 TintBench"; // 벤치마크 오브젝트 최상위 이름

    static readonly string[] Modes = // 측정 단계별 모드 이름 목록
    {
        "기준 (벤치 없음)", "① 틴트 없음 (흰색 100개)", "② SpriteRenderer.color", "③ material.color (복제 100개)", "④ MaterialPropertyBlock",
    };

    static int _step = -1, _waitUntil; // 현재 진행 단계 및 대기 목표 프레임
    static float _timeScale; // 측정 전 시간 배율 백업
    static bool _srpOriginal; // 측정 전 SRP Batcher 활성화 상태 백업
    static GameObject _root; // 생성된 벤치마크 오브젝트 루트
    static Material _shared; // 원본 공유 머티리얼
    static readonly List<SpriteRenderer> _srs = new(); // 생성된 스프라이트 렌더러 목록
    static readonly List<Material> _instances = new(); // 복제된 머티리얼 인스턴스 목록
    static readonly int[,] _dc = new int[2, 5], _sp = new int[2, 5], _srp = new int[2, 5]; // 렌더링 통계 저장 배열
    static Color[] _colors; // 테스트에 사용할 팔레트 색상 배열

    static int Pass => _step / Modes.Length; // SRP Batcher 활성 패스 인덱스 (0: ON, 1: OFF)
    static int Mode => _step % Modes.Length; // 현재 틴트 적용 모드 인덱스

    [MenuItem("CG2 Lab/6주차/4-1. 측정 — 틴트 방법별 배칭 (Play 중)", priority = 41)]
    static void Start() // 틴트 렌더링 비용 벤치마크 측정 시작
    {
        if (!EditorApplication.isPlaying)
        {
            EditorUtility.DisplayDialog("틴트 측정", "Play 중에 실행하세요. (Game 뷰 1920×1080 · Stats 켜기)", "확인");
            return;
        }
        if (_step >= 0) { Debug.Log("[틴트 측정] 이미 진행 중입니다."); return; }

        var enemy = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/StarterProject/Prefabs/Enemy.prefab");
        var src = enemy != null ? enemy.GetComponent<SpriteRenderer>() : null;
        if (src == null || Camera.main == null) { Debug.LogError("[틴트 측정] Enemy 프리팹 또는 MainCamera가 없습니다."); return; }

        var theme = Object.FindAnyObjectByType<CG2Theme>();
        var p = theme != null && theme.palette != null ? theme.palette : PaletteStudioWindow.EnsureMyPalette();
        _colors = new[] { p.accent, p.sub2, p.danger, p.text, CG2Palette.ShiftValue(p.accent, -0.2f) };

        _timeScale = Time.timeScale;
        Time.timeScale = 0f;
        _srpOriginal = GraphicsSettings.useScriptableRenderPipelineBatching;
        Build(src);
        _step = 0;
        Enter();
        EditorApplication.update += Tick;
        Debug.Log($"[틴트 측정] 시작 — SRP Batcher ON/OFF × {Modes.Length}단계 × {SETTLE}프레임. 측정 중에는 게임이 멈춘다.");
    }

    static void Build(SpriteRenderer src) // 10×10 격자로 테스트용 스프라이트 100개 배치
    {
        _shared = src.sharedMaterial;
        _root = new GameObject(ROOT);
        var cam = Camera.main.transform.position;
        for (int i = 0; i < COUNT; i++)
        {
            var go = new GameObject($"Tint {i}");
            go.transform.SetParent(_root.transform);
            go.transform.position = new Vector3(cam.x - 9 + (i % 10) * 2f, cam.y - 5 + (i / 10) * 1.1f, 0);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = src.sprite;
            sr.sharedMaterial = _shared;
            sr.sortingLayerID = src.sortingLayerID;
            sr.sortingOrder = src.sortingOrder;
            _srs.Add(sr);
        }
    }

    static void Enter() // 현재 단계의 SRP Batcher 및 틴트 방식 세팅
    {
        GraphicsSettings.useScriptableRenderPipelineBatching = Pass == 0;
        _root.SetActive(Mode != 0);
        DestroyInstances();

        var mpb = new MaterialPropertyBlock();
        for (int i = 0; i < _srs.Count; i++)
        {
            var sr = _srs[i];
            var c = _colors[i % _colors.Length];
            sr.sharedMaterial = _shared;
            sr.color = Color.white;
            sr.SetPropertyBlock(null);
            switch (Mode)
            {
                case 2: sr.color = c; break;
                case 3:
                    var inst = sr.material;
                    inst.color = c;
                    _instances.Add(inst);
                    break;
                case 4:
                    mpb.SetColor("_Color", c);
                    sr.SetPropertyBlock(mpb);
                    break;
            }
        }
        _waitUntil = Time.frameCount + SETTLE;
    }

    static void Tick() // 프레임 대기 후 렌더링 통계 기록 및 다음 단계 전환
    {
        if (!EditorApplication.isPlaying) { Finish(false); return; }
        if (Time.frameCount < _waitUntil) return;

        _dc[Pass, Mode] = UnityStats.drawCalls;
        _sp[Pass, Mode] = UnityStats.setPassCalls;
        _srp[Pass, Mode] = GetSrpBatcherDrawCalls();

        _step++;
        if (_step >= Modes.Length * 2) { Finish(true); return; }
        Enter();
    }

    static int GetSrpBatcherDrawCalls() // 유니티 버전별 SRP Batcher 드로우콜 통계 안전 조회
    {
        var prop = typeof(UnityStats).GetProperty("srpBatcherDrawCalls", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        return prop != null ? (int)prop.GetValue(null) : 0;
    }

    static void DestroyInstances() // 복제된 머티리얼 인스턴스 메모리 해제
    {
        foreach (var m in _instances) Object.Destroy(m);
        _instances.Clear();
    }

    static void Finish(bool ok) // 측정 종료 후 오브젝트·설정 복원 및 결과 표 출력
    {
        EditorApplication.update -= Tick;
        DestroyInstances();
        if (_root != null) Object.Destroy(_root);
        _srs.Clear();
        GraphicsSettings.useScriptableRenderPipelineBatching = _srpOriginal;
        if (EditorApplication.isPlaying) Time.timeScale = _timeScale;
        _step = -1;
        if (!ok) { Debug.LogWarning("[틴트 측정] Play가 끝나 측정을 중단했습니다. SRP Batcher 설정은 원래대로 돌렸습니다."); return; }

        var sb = new StringBuilder();
        sb.AppendLine($"[측정] 틴트 방법별 렌더링 비용 — 적 스프라이트 {COUNT}개 · Game 뷰 {Screen.width}×{Screen.height}");
        sb.AppendLine("| 방법 | ON DrawCalls | ON SetPass | ON SRP Batch 경유 | OFF DrawCalls | OFF SetPass |");
        sb.AppendLine("|---|---|---|---|---|---|");
        for (int m = 0; m < Modes.Length; m++)
            sb.AppendLine($"| {Modes[m]} | {_dc[0, m]} | {_sp[0, m]} | {_srp[0, m]} | {_dc[1, m]} | {_sp[1, m]} |");
        sb.Append("        ON : ③은 ②와 같고 ④에서 SetPass가 튄다 — SRP Batcher는 '같은 셰이더'면 머티리얼이 달라도 묶는다. MPB는 그 호환을 깬다.\n" +
                  "        OFF: ②는 배칭되고 ③은 머티리얼 수만큼 늘어난다. → 결론: 개체 틴트는 SpriteRenderer.color(정점 색)가 어느 쪽에서도 안전하다.\n" +
                  $"        SRP Batcher 설정 복구 → {(_srpOriginal ? "ON" : "OFF")}");
        Week6Common.Save("tint_bench", sb.ToString());
        Debug.Log(sb.ToString());
    }
}