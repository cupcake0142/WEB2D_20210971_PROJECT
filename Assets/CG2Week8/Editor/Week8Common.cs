using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

public static class Week8Common
{
    public const string ROOT = "Assets/CG2Week8"; // 8주차 에셋 루트 경로
    public const string CAPTURES = ROOT + "/Captures"; // 스크린샷 저장 경로
    public const string BACKUP = ROOT + "/Backup"; // 조명 설정 백업 경로
    public const string MENU = "CG2 Lab/8주차/"; // 8주차 상단 메뉴 경로
    public const string STORE = "Library/CG2Week8"; // 측정 기록 로컬 저장 경로
    public const string GROUND_PNG = "Assets/CG2Week4/Art/tile_ground_32.png"; // 바닥 타일 텍스처 경로
    public const string WALL_PNG = "Assets/CG2Week4/Art/tile_wall_32.png"; // 벽 타일 텍스처 경로
    public const string TORCH = "Torch"; // 횃불 조명 기본 이름
    public const string LANTERN = "Player Lantern"; // 플레이어 랜턴 이름
    public const string LAMPS = "CG2 Street Lamps"; // 가로등 부모 오브젝트 이름
    public const string KEYS = "CG2 Light Keys"; // 조명 제어 키 오브젝트 이름
    public const string ENTITY_LIGHT = "CG2 Entity Light"; // 캐릭터 전용 전역 조명 이름
    public const string GROUND_LIGHT = "Global Light 2D"; // 배경 전용 전역 조명 이름
    public const int W = 1280, H = 720; // 기본 캡처 해상도

    public static void Save(string key, string value) // 측정 데이터를 텍스트 파일로 저장
    {
        Directory.CreateDirectory(STORE);
        File.WriteAllText($"{STORE}/{key}.txt", value);
    }

    public static string Load(string key) // 저장된 측정 데이터를 문자열로 로드
    {
        string p = $"{STORE}/{key}.txt";
        return File.Exists(p) ? File.ReadAllText(p) : "";
    }

    public static bool Busy(string title) // 플레이 모드 실행 중 여부 확인
    {
        if (!EditorApplication.isPlaying) return false;
        EditorUtility.DisplayDialog(title, "Play를 멈춘 뒤 실행하세요.", "확인");
        return true;
    }

    public static void ApplyToAllLayers(Light2D light) // 조명이 모든 Sorting Layer를 비추도록 설정
    {
        var so = new SerializedObject(light);
        var prop = so.FindProperty("m_ApplyToSortingLayers");
        var layers = SortingLayer.layers;
        prop.arraySize = layers.Length;
        for (int i = 0; i < layers.Length; i++) prop.GetArrayElementAtIndex(i).intValue = layers[i].id;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    public static void SetLightSerialized(Light2D l, Light2D.NormalMapQuality q, float distance, bool shadows, float strength, float softness) // 조명의 노멀 맵 및 그림자 직렬화 속성 설정
    {
        var so = new SerializedObject(l);
        so.FindProperty("m_NormalMapQuality").intValue = (int)q;
        so.FindProperty("m_NormalMapDistance").floatValue = distance;
        so.FindProperty("m_ShadowsEnabled").boolValue = shadows;
        so.FindProperty("m_ShadowIntensity").floatValue = strength;
        so.FindProperty("m_ShadowSoftness").floatValue = softness;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    public static float ShadowSoftness(Light2D l) => new SerializedObject(l).FindProperty("m_ShadowSoftness").floatValue; // 그림자 부드러움 수치 반환

    public static Light2D Named(string name) // 지정된 이름의 Light2D 컴포넌트 검색
    {
        foreach (var l in Object.FindObjectsByType<Light2D>(FindObjectsSortMode.None))
            if (l.name == name) return l;
        return null;
    }

    public static Light2D FindTorch() => Named(TORCH) ?? Named("Test Light"); // 횃불 또는 테스트 조명 검색

    public static List<Light2D> DirectionalLights() // 측정용을 제외한 모든 비전역 조명 목록 반환
    {
        var list = new List<Light2D>();
        foreach (var l in Object.FindObjectsByType<Light2D>(FindObjectsSortMode.None))
            if (l.lightType != Light2D.LightType.Global && !l.name.StartsWith("CG2 Measure")) list.Add(l);
        return list;
    }

    public static Camera FixedCamera() // 월드 원점을 고정 촬영하는 임시 카메라 생성
    {
        var main = Camera.main;
        var go = new GameObject("CG2 Measure Camera") { hideFlags = HideFlags.DontSave };
        var cam = go.AddComponent<Camera>();
        cam.CopyFrom(main);
        go.AddComponent<UniversalAdditionalCameraData>();
        cam.enabled = false;
        cam.transform.position = new Vector3(0, 0, main.transform.position.z);
        return cam;
    }

    public static Texture2D Shoot(Camera cam, int w = W, int h = H) // 카메라 화면을 렌더링해 sRGB 텍스처로 반환
    {
        var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        cam.aspect = (float)w / h;
        cam.targetTexture = rt;
        cam.Render();
        cam.targetTexture = null;
        cam.ResetAspect();
        var active = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        RenderTexture.active = active;
        rt.Release();
        Object.DestroyImmediate(rt);
        if (Measure(tex).Range < 1f) Debug.LogWarning($"[측정] 빈 화면이 찍혔다 — 이 측정은 버리고 메뉴를 다시 누른다. (카메라 {cam.transform.position} · 크기 {cam.orthographicSize} · near {cam.nearClipPlane} · far {cam.farClipPlane} · 마스크 {cam.cullingMask})");
        return tex;
    }

    public static float Gray(Color32 c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b; // 픽셀 색상의 상대 휘도 계산

    public struct Stat // 화면 밝기 분포 통계 구조체
    {
        public float dark, mid, bright, white; // 하위 5%, 중앙값, 상위 5% 밝기 및 백색 포화 비율
        public float Range => bright - dark; // 명암 폭 반환 프로퍼티
    }

    public static Stat Measure(Texture2D t) // 텍스처의 히스토그램 기반 밝기 분포 통계 산출
    {
        var px = t.GetPixels32();
        var hist = new int[256];
        int white = 0;
        foreach (var c in px)
        {
            hist[Mathf.Clamp(Mathf.RoundToInt(Gray(c)), 0, 255)]++;
            if (c.r >= 250 && c.g >= 250 && c.b >= 250) white++;
        }
        return new Stat
        {
            dark = Percentile(hist, px.Length, 0.05f),
            mid = Percentile(hist, px.Length, 0.5f),
            bright = Percentile(hist, px.Length, 0.95f),
            white = 100f * white / px.Length
        };
    }

    public static int Percentile(int[] hist, int total, float q) // 히스토그램에서 특정 백분위수 밝기 값 계산
    {
        int need = Mathf.CeilToInt(total * q), sum = 0;
        for (int i = 0; i < 256; i++) { sum += hist[i]; if (sum >= need) return i; }
        return 255;
    }

    public static float ChangedPercent(Texture2D a, Texture2D b, float threshold = 30f) // 두 이미지 간 밝기 변화 픽셀 비율(%) 계산
    {
        var pa = a.GetPixels32(); var pb = b.GetPixels32();
        int n = 0;
        for (int i = 0; i < pa.Length; i++) if (Mathf.Abs(Gray(pa[i]) - Gray(pb[i])) >= threshold) n++;
        return 100f * n / pa.Length;
    }

    public static void SavePng(Texture2D t, string path) // 텍스처를 PNG 파일로 저장
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllBytes(path, t.EncodeToPNG());
    }

    public static Texture2D LoadPng(string path) // 파일 경로로부터 PNG 텍스처 로드
    {
        if (!File.Exists(path)) return null;
        var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
        t.LoadImage(File.ReadAllBytes(path));
        return t;
    }

    public static float Albedo(string png) // PNG 불투명 픽셀의 평균 선형 반사율 계산
    {
        var t = LoadPng(png);
        if (t == null) return 0;
        double s = 0; int n = 0;
        foreach (var c in t.GetPixels32())
        {
            if (c.a < 128) continue;
            s += 0.2126 * Mathf.GammaToLinearSpace(c.r / 255f) + 0.7152 * Mathf.GammaToLinearSpace(c.g / 255f) + 0.0722 * Mathf.GammaToLinearSpace(c.b / 255f);
            n++;
        }
        Object.DestroyImmediate(t);
        return n > 0 ? (float)(s / n) : 0;
    }
}