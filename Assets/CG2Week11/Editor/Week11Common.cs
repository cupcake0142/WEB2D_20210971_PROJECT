using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

public static class Week11Common
{
    public const string MENU = "CG2 Lab/11주차/"; // 11주차 상단 메뉴 경로
    public const string ROOT = "Assets/CG2Week11"; // 11주차 에셋 루트 경로
    public const string GRAPH = ROOT + "/Shaders/SG_Dissolve.shadergraph"; // 디졸브 셰이더 그래프 경로
    public const string MATERIAL = ROOT + "/Materials/M_Dissolve.mat"; // 디졸브 머티리얼 경로
    public const string W10_GRAPH = "Assets/CG2Week10/Shaders/SG_HitFlash.shadergraph"; // 10주차 피격 플래시 셰이더 그래프 경로
    public const string W10_MATERIAL = "Assets/CG2Week10/Materials/M_HitFlash.mat"; // 10주차 피격 플래시 머티리얼 경로
    public const string ENEMY_PREFAB = "Assets/StarterProject/Prefabs/Enemy.prefab"; // 적 프리팹 경로
    public const string ENEMY_AI = "Assets/StarterProject/Scripts/EnemyAI.cs"; // 적 AI 스크립트 경로
    public const string HEALTH = "Assets/StarterProject/Scripts/Health.cs"; // 체력 관리 스크립트 경로
    public const string STORE = "Library/CG2Week11"; // 측정 데이터 로컬 저장 경로
    public const string CAPTURES = ROOT + "/Captures"; // 캡처 이미지 저장 경로
    public const string COMPARE = ROOT + "/Compare"; // 비교용 셰이더 그래프 저장 경로

    public static void Save(string key, string value) { Directory.CreateDirectory(STORE); File.WriteAllText($"{STORE}/{key}.txt", value); } // 측정 데이터를 파일로 저장
    public static string Load(string key) { var p = $"{STORE}/{key}.txt"; return File.Exists(p) ? File.ReadAllText(p) : ""; } // 저장된 측정 데이터를 문자열로 로드

    public static bool Busy(string title) // 플레이 모드 실행 중 여부 확인
    {
        if (!EditorApplication.isPlaying) return false;
        EditorUtility.DisplayDialog(title, "Play를 멈춘 뒤 실행하세요.", "확인");
        return true;
    }

    public static Shader StudentShader() => AssetDatabase.LoadAssetAtPath<Shader>(GRAPH); // 생성된 디졸브 셰이더 로드
    public static Material StudentMaterial() => AssetDatabase.LoadAssetAtPath<Material>(MATERIAL); // 생성된 디졸브 머티리얼 로드

    public static Camera ZoomCamera(Bounds b, float margin = 1.3f) // 경계 영역을 확대 촬영하는 임시 카메라 생성
    {
        var main = Camera.main;
        var go = new GameObject("CG2 Measure Camera") { hideFlags = HideFlags.DontSave };
        var cam = go.AddComponent<Camera>();
        cam.CopyFrom(main);
        go.AddComponent<UniversalAdditionalCameraData>();
        cam.enabled = false;
        cam.orthographicSize = Mathf.Max(b.size.x, b.size.y) * 0.5f * margin;
        cam.transform.position = new Vector3(b.center.x, b.center.y, main.transform.position.z);
        return cam;
    }

    public static Texture2D Shoot(Camera cam, int w, int h) // 임시 카메라로 화면을 렌더링해 sRGB 텍스처 반환
    {
        var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        cam.aspect = (float)w / h;
        cam.targetTexture = rt;
        cam.Render();
        cam.targetTexture = null;
        var active = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        RenderTexture.active = active;
        rt.Release();
        Object.DestroyImmediate(rt);
        return tex;
    }

    public static float Gray(Color32 c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b; // 픽셀 색상의 상대 휘도 계산

    public class Mask // 스프라이트 원본 알파 영역 판별 클래스
    {
        readonly Texture2D _t; readonly bool _flip; readonly Rect _r; readonly Vector2 _pivot; readonly float _ppu; // 텍스처, 반전, 영역, 피벗, PPU 정보
        readonly Transform _tr; // 대상 트랜스폼 참조
        public Mask(SpriteRenderer sr) // 스프라이트 렌더러 기반 알파 마스크 초기화
        {
            _t = new Texture2D(2, 2);
            _t.LoadImage(File.ReadAllBytes(AssetDatabase.GetAssetPath(sr.sprite)));
            _flip = sr.flipX;
            _r = sr.sprite.rect;
            _pivot = sr.sprite.pivot;
            _ppu = sr.sprite.pixelsPerUnit;
            _tr = sr.transform;
        }
        public bool InsideWorld(Vector2 world) // 월드 좌표의 원본 픽셀 불투명 여부 판별
        {
            Vector2 local = _tr.InverseTransformPoint(new Vector3(world.x, world.y, _tr.position.z));
            float px = local.x * _ppu + _pivot.x, py = local.y * _ppu + _pivot.y;
            if (_flip) px = _r.width - px;
            if (px < 0 || py < 0 || px >= _r.width || py >= _r.height) return false;
            return _t.GetPixel((int)(_r.x + px), (int)(_r.y + py)).a >= 0.5f;
        }
        public void Free() => Object.DestroyImmediate(_t); // 임시 텍스처 메모리 해제
    }

    public static Vector2 World(Camera cam, int x, int y, int w, int h) // 캡처 이미지 픽셀 좌표를 월드 좌표로 변환
    {
        float halfH = cam.orthographicSize, halfW = halfH * w / h;
        Vector2 c = cam.transform.position;
        return new Vector2(c.x - halfW + (x + 0.5f) / w * 2 * halfW, c.y - halfH + (y + 0.5f) / h * 2 * halfH);
    }

    public struct Count // 디졸브 픽셀 상태 분류 집계 구조체
    {
        public int inside, remain, glow, intact; // 전체 내부, 잔존, 발광 경계, 원본 유지 픽셀 수
        public float opacity; // 평균 추정 불투명도
        public float RemainPct => inside > 0 ? 100f * remain / inside : 0; // 잔존 픽셀 비율(%) 반환
        public float GlowPct => inside > 0 ? 100f * glow / inside : 0; // 발광 경계 픽셀 비율(%) 반환
        public float IntactOfRemainPct => remain > 0 ? 100f * intact / remain : 0; // 잔존 픽셀 중 원본 유지 비율(%) 반환
    }

    public static Count Classify(Texture2D shot, Texture2D bg, Texture2D orig, Camera cam, Mask m) // 캡처 이미지를 배경·원본과 비교해 픽셀 상태 분류
    {
        int w = shot.width, h = shot.height;
        var p = shot.GetPixels32(); var b = bg.GetPixels32(); var o = orig.GetPixels32();
        var r = new Count(); double op = 0;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                if (!m.InsideWorld(World(cam, x, y, w, h))) continue;
                int i = y * w + x; r.inside++;
                int dBg = Mathf.Abs(p[i].r - b[i].r) + Mathf.Abs(p[i].g - b[i].g) + Mathf.Abs(p[i].b - b[i].b);
                int dOrig = Mathf.Abs(o[i].r - b[i].r) + Mathf.Abs(o[i].g - b[i].g) + Mathf.Abs(o[i].b - b[i].b);
                if (dOrig > 0) op += Mathf.Clamp01((float)dBg / dOrig);
                if (dBg > 6)
                {
                    r.remain++;
                    if (p[i].r - o[i].r >= 30 && p[i].r > p[i].b + 30) r.glow++;
                    if (Mathf.Abs(p[i].r - o[i].r) + Mathf.Abs(p[i].g - o[i].g) + Mathf.Abs(p[i].b - o[i].b) <= 6) r.intact++;
                }
            }
        r.opacity = r.inside > 0 ? (float)(op / r.inside) : 0;
        return r;
    }

    public static void SavePng(Texture2D t, string path) // 텍스처를 PNG 파일로 저장
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllBytes(path, t.EncodeToPNG());
    }

    public static Texture2D Strip(params Texture2D[] shots) // 동일 크기의 여러 텍스처를 가로로 병합
    {
        int w = shots[0].width, h = shots[0].height;
        var t = new Texture2D(w * shots.Length, h, TextureFormat.RGBA32, false);
        for (int i = 0; i < shots.Length; i++) t.SetPixels32(i * w, 0, w, h, shots[i].GetPixels32());
        t.Apply();
        return t;
    }

    public static SpriteRenderer NearestEnemy(bool aliveOnly = true, bool pooledOnly = false) // 조건에 맞는 가장 가까운 적 스프라이트 렌더러 검색
    {
        var p = GameObject.FindWithTag("Player");
        SpriteRenderer best = null; float d = float.MaxValue;
        foreach (var sr in Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None))
        {
            if (!sr.CompareTag("Enemy") || !sr.gameObject.activeInHierarchy || !sr.enabled) continue;
            if (pooledOnly && sr.GetComponentInParent<ObjectPool>() == null) continue;
            var h = sr.GetComponent<Health>(); if (aliveOnly && h != null && h.IsDead) continue;
            float dd = p ? (sr.transform.position - p.transform.position).sqrMagnitude : 0;
            if (dd < d) { d = dd; best = sr; }
        }
        return best;
    }

    public static System.Action Bright() // 측정을 위해 캐릭터 전역 조명을 일시적으로 흰색 1로 밝히고 복구 액션 반환
    {
        Light2D l = null;
        foreach (var x in Object.FindObjectsByType<Light2D>(FindObjectsSortMode.None)) if (x.name == "CG2 Entity Light") l = x;
        if (l == null) return () => { };
        float i = l.intensity; Color c = l.color;
        l.intensity = 1; l.color = Color.white;
        return () => { if (l) { l.intensity = i; l.color = c; } };
    }

    public static float Amount(SpriteRenderer sr) // 렌더러 공유 머티리얼의 _DissolveAmount 값 조회
    {
        var m = sr.sharedMaterial;
        return m != null && m.HasProperty("_DissolveAmount") ? m.GetFloat("_DissolveAmount") : float.NaN;
    }
}