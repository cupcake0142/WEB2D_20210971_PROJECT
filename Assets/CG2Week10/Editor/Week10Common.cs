using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

public static class Week10Common
{
    public const string MENU = "CG2 Lab/10주차/"; // 10주차 상단 메뉴 경로
    public const string ROOT = "Assets/CG2Week10"; // 10주차 에셋 루트 경로
    public const string GRAPH = ROOT + "/Shaders/SG_HitFlash.shadergraph"; // 피격 점멸 셰이더 그래프 경로
    public const string MATERIAL = ROOT + "/Materials/M_HitFlash.mat"; // 피격 점멸 머티리얼 경로
    public const string ENEMY_PREFAB = "Assets/StarterProject/Prefabs/Enemy.prefab"; // 적 프리팹 경로
    public const string HIT_RECEIVER = "Assets/StarterProject/Scripts/HitReceiver.cs"; // 피격 수신 스크립트 경로
    public const string DEFAULT_MAT = "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Lit-Default.mat"; // 기본 Lit 머티리얼 경로
    public const string STORE = "Library/CG2Week10"; // 측정 결과 로컬 저장 경로
    public const string CAPTURES = ROOT + "/Captures"; // 캡처 이미지 저장 경로
    public const string ENTITY_LIGHT = "CG2 Entity Light"; // 캐릭터 전역 조명 이름

    public static void Save(string key, string value) { Directory.CreateDirectory(STORE); File.WriteAllText($"{STORE}/{key}.txt", value); } // 측정 데이터를 파일로 저장
    public static string Load(string key) { var p = $"{STORE}/{key}.txt"; return File.Exists(p) ? File.ReadAllText(p) : ""; } // 저장된 측정 데이터를 문자열로 로드

    public static bool Busy(string title) // 플레이 모드 실행 중 여부 확인
    {
        if (!EditorApplication.isPlaying) return false;
        EditorUtility.DisplayDialog(title, "Play를 멈춘 뒤 실행하세요.", "확인");
        return true;
    }

    public static Shader StudentShader() => AssetDatabase.LoadAssetAtPath<Shader>(GRAPH); // 생성된 셰이더 에셋 로드
    public static Material StudentMaterial() => AssetDatabase.LoadAssetAtPath<Material>(MATERIAL); // 생성된 머티리얼 에셋 로드
    public static Material DefaultMaterial() => AssetDatabase.LoadAssetAtPath<Material>(DEFAULT_MAT); // URP 기본 Sprite-Lit 머티리얼 로드

    public static Camera ZoomCamera(Bounds b, float margin = 1.3f) // 경계 영역을 꽉 채워 촬영하는 임시 카메라 생성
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

    public static Texture2D Shoot(Camera cam, int w, int h) // 임시 카메라로 화면을 렌더링하여 sRGB 텍스처 반환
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
    public static float Linear(float srgb255) => Mathf.GammaToLinearSpace(srgb255 / 255f); // 0~255 sRGB 값을 선형 공간 값으로 변환

    public class Mask // 스프라이트 원본 알파 영역 판별 클래스
    {
        readonly Texture2D _t; readonly bool _flip; readonly Rect _r; readonly Vector2 _pivot; readonly float _ppu; // 텍스처, 반전, 영역, 피벗, PPU 정보
        readonly Bounds _b; readonly Transform _tr; // 월드 경계 및 트랜스폼 참조
        public Mask(SpriteRenderer sr) // 스프라이트 렌더러 기반 알파 마스크 초기화
        {
            _t = new Texture2D(2, 2);
            _t.LoadImage(File.ReadAllBytes(AssetDatabase.GetAssetPath(sr.sprite)));
            _flip = sr.flipX;
            _r = sr.sprite.rect;
            _pivot = sr.sprite.pivot;
            _ppu = sr.sprite.pixelsPerUnit;
            _b = sr.bounds;
            _tr = sr.transform;
        }
        public bool Inside(float u, float v) // 정규화 경계 좌표의 원본 픽셀 불투명 여부 판별
        {
            var world = new Vector3(_b.min.x + u * _b.size.x, _b.min.y + v * _b.size.y, _tr.position.z);
            Vector2 local = _tr.InverseTransformPoint(world);
            float px = local.x * _ppu + _pivot.x, py = local.y * _ppu + _pivot.y;
            if (_flip) px = _r.width - px;
            if (px < 0 || py < 0 || px >= _r.width || py >= _r.height) return false;
            return _t.GetPixel((int)(_r.x + px), (int)(_r.y + py)).a >= 0.5f;
        }
        public void Free() => Object.DestroyImmediate(_t); // 임시 텍스처 메모리 해제
    }

    public struct Region { public float inside, outside, insideLinear; public int nIn, nOut; public Color insideColor; } // 스프라이트 내·외부 측정 통계 구조체

    public static Region Measure(Texture2D shot, Camera cam, SpriteRenderer sr, Mask m) // 캡처 이미지에서 스프라이트 안팎 평균 밝기 및 색상 측정
    {
        int w = shot.width, h = shot.height;
        float halfH = cam.orthographicSize, halfW = halfH * w / h;
        Vector2 c = cam.transform.position;
        var b = sr.bounds;
        var px = shot.GetPixels32();
        double si = 0, so = 0, r = 0, g = 0, bl = 0, lin = 0; int ni = 0, no = 0;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float wx = c.x - halfW + (x + 0.5f) / w * 2 * halfW, wy = c.y - halfH + (y + 0.5f) / h * 2 * halfH;
                if (wx < b.min.x || wx > b.max.x || wy < b.min.y || wy > b.max.y) continue;
                var p = px[y * w + x];
                if (m.Inside((wx - b.min.x) / b.size.x, (wy - b.min.y) / b.size.y)) { si += Gray(p); lin += 0.2126 * Linear(p.r) + 0.7152 * Linear(p.g) + 0.0722 * Linear(p.b); r += p.r; g += p.g; bl += p.b; ni++; }
                else { so += Gray(p); no++; }
            }
        return new Region
        {
            inside = ni > 0 ? (float)(si / ni) : 0, insideLinear = ni > 0 ? (float)(lin / ni) : 0, outside = no > 0 ? (float)(so / no) : 0, nIn = ni, nOut = no,
            insideColor = ni > 0 ? new Color((float)(r / ni / 255), (float)(g / ni / 255), (float)(bl / ni / 255)) : Color.black
        };
    }

    public static float ChangedInside(Texture2D a, Texture2D b2, Camera cam, SpriteRenderer sr, Mask m) // 두 이미지 간 스프라이트 내부 밝기 변화 픽셀 비율(%) 계산
    {
        int w = a.width, h = a.height;
        float halfH = cam.orthographicSize, halfW = halfH * w / h;
        Vector2 c = cam.transform.position;
        var bb = sr.bounds;
        var pa = a.GetPixels32(); var pb = b2.GetPixels32();
        int n = 0, ch = 0;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float wx = c.x - halfW + (x + 0.5f) / w * 2 * halfW, wy = c.y - halfH + (y + 0.5f) / h * 2 * halfH;
                if (wx < bb.min.x || wx > bb.max.x || wy < bb.min.y || wy > bb.max.y) continue;
                if (!m.Inside((wx - bb.min.x) / bb.size.x, (wy - bb.min.y) / bb.size.y)) continue;
                n++;
                if (Mathf.Abs(Gray(pa[y * w + x]) - Gray(pb[y * w + x])) >= 30f) ch++;
            }
        return n > 0 ? 100f * ch / n : 0;
    }

    public static void SavePng(Texture2D t, string path) // 텍스처를 PNG 파일로 저장
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllBytes(path, t.EncodeToPNG());
    }

    public static SpriteRenderer NearestEnemy() // 플레이어와 가장 가까운 활성 적 스프라이트 렌더러 검색
    {
        var p = GameObject.FindWithTag("Player");
        SpriteRenderer best = null; float d = float.MaxValue;
        foreach (var sr in Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None))
        {
            if (!sr.CompareTag("Enemy") || !sr.gameObject.activeInHierarchy || !sr.enabled) continue;
            float dd = p ? (sr.transform.position - p.transform.position).sqrMagnitude : 0;
            if (dd < d) { d = dd; best = sr; }
        }
        return best;
    }

    public static Light2D Named(string name) // 지정된 이름의 Light2D 컴포넌트 검색
    {
        foreach (var l in Object.FindObjectsByType<Light2D>(FindObjectsSortMode.None)) if (l.name == name) return l;
        return null;
    }
}