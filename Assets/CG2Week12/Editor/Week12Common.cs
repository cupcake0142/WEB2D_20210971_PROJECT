using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

/// <summary>
/// 12주차 메뉴들이 같이 쓰는 도우미 (11주차 Week11Common과 같은 방식 — 11주차 패키지가 없어도 돌도록 따로 둔다).
///   경로 — 학생이 만드는 그래프 · 머티리얼 · 프리팹 · 스크립트
///   Shoot — 임시 카메라로 한 번만 그린다
///   학생이 고치는 스크립트(EnemyAI)는 이름으로 찾는다 — 고치는 중이어도 이 폴더가 컴파일된다
/// </summary>
public static class Week12Common
{
    public const string MENU = "CG2 Lab/12주차/";
    public const string ROOT = "Assets/CG2Week12";
    public const string GRAPH = ROOT + "/Shaders/SG_MagicCircle.shadergraph";
    public const string MATERIAL = ROOT + "/Materials/M_MagicCircle.mat";
    public const string FX_ADD_GRAPH = ROOT + "/Shaders/SG_FX_Add.shadergraph";
    public const string FX_ALPHA_GRAPH = ROOT + "/Shaders/SG_FX_Alpha.shadergraph";
    public const string FX_FLASH_MAT = ROOT + "/Materials/M_FX_Flash.mat";
    public const string FX_SPARK_MAT_PATH = ROOT + "/Materials/M_FX_Spark.mat";
    public const string FX_SMOKE_MAT = ROOT + "/Materials/M_FX_Smoke.mat";
    public const string TRAIL_MAT = ROOT + "/Materials/M_FX_Trail.mat";
    public const string WHITE = ROOT + "/FX/T_White4.png";
    public const string EXPLOSION = ROOT + "/Prefabs/FX_Explosion.prefab";
    public const string ENEMY_PREFAB = "Assets/StarterProject/Prefabs/Enemy.prefab";
    public const string PROJECTILE_PREFAB = "Assets/StarterProject/Prefabs/Projectile.prefab";
    public const string ENEMY_AI = "Assets/StarterProject/Scripts/EnemyAI.cs";
    public const string PROJECTILE = "Assets/StarterProject/Scripts/Projectile.cs";
    public const string STORE = "Library/CG2Week12";
    public const string CAPTURES = ROOT + "/Captures";
    public const string LAB = "CG2 Particle Lab";        // 2단계 실험대(씬 오브젝트)
    public const string CIRCLE = "CG2 Magic Circle";     // 1단계 마법진(플레이어 자식)
    public static readonly Vector3 STAGE = new Vector3(120, 120, 0);   // 측정 무대 — 다른 조명 · 적이 없는 먼 곳

    public static void Save(string key, string value) { Directory.CreateDirectory(STORE); File.WriteAllText($"{STORE}/{key}.txt", value); }
    public static string Load(string key) { var p = $"{STORE}/{key}.txt"; return File.Exists(p) ? File.ReadAllText(p) : ""; }

    public static bool Busy(string title)
    {
        if (!EditorApplication.isPlaying) return false;
        EditorUtility.DisplayDialog(title, "Play를 멈춘 뒤 실행하세요.", "확인");
        return true;
    }

    public static Type Find(string name) => Type.GetType(name + ", Assembly-CSharp");

    /// <summary>bounds를 꽉 채워 찍는 임시 카메라. 메인 카메라 설정(렌더러 · 배경)을 복사한다.</summary>
    public static Camera Cam(Vector3 center, float halfSize)
    {
        var main = Camera.main;
        var go = new GameObject("CG2 Measure Camera") { hideFlags = HideFlags.DontSave };
        var cam = go.AddComponent<Camera>();
        if (main) cam.CopyFrom(main);
        go.AddComponent<UniversalAdditionalCameraData>();
        cam.enabled = false;
        cam.orthographic = true;
        cam.orthographicSize = halfSize;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.black;
        cam.transform.position = new Vector3(center.x, center.y, -10);
        return cam;
    }

    public static Texture2D Shoot(Camera cam, int w, int h)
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

    public static float Gray(Color32 c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;

    public static void SavePng(Texture2D t, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllBytes(path, t.EncodeToPNG());
    }

    /// <summary>여러 장을 가로로 붙인다(같은 크기). 사이에 2픽셀 회색 줄.</summary>
    public static Texture2D Strip(params Texture2D[] shots)
    {
        int w = shots[0].width, h = shots[0].height, gap = 2;
        var t = new Texture2D(w * shots.Length + gap * (shots.Length - 1), h, TextureFormat.RGBA32, false);
        var fill = new Color32[t.width * h];
        for (int i = 0; i < fill.Length; i++) fill[i] = new Color32(90, 90, 90, 255);
        t.SetPixels32(fill);
        for (int i = 0; i < shots.Length; i++) t.SetPixels32(i * (w + gap), 0, w, h, shots[i].GetPixels32());
        t.Apply();
        return t;
    }

    /// <summary>HDR 색 창과 같은 단위: 색 × 2^intensity (10주차와 같다)</summary>
    public static Color Hdr(Color c, float intensity) { float k = Mathf.Pow(2, intensity); return new Color(c.r * k, c.g * k, c.b * k, c.a); }

    /// <summary>흰 4 × 4 스프라이트 — 마법진을 올릴 '바탕'. 무늬는 셰이더가 계산하고 그림은 흰색 한 장뿐이다.</summary>
    public static Sprite WhiteSprite()
    {
        if (!File.Exists(WHITE))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(WHITE));
            var t = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            var px = new Color32[16]; for (int i = 0; i < 16; i++) px[i] = new Color32(255, 255, 255, 255);
            t.SetPixels32(px); t.Apply();
            File.WriteAllBytes(WHITE, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(WHITE);
            var imp = (TextureImporter)AssetImporter.GetAtPath(WHITE);
            imp.textureType = TextureImporterType.Sprite;
            imp.spritePixelsPerUnit = 4;          // 1 유닛 = 1칸
            imp.filterMode = FilterMode.Point;
            imp.mipmapEnabled = false;
            var s = new TextureImporterSettings(); imp.ReadTextureSettings(s); s.spriteMeshType = SpriteMeshType.FullRect; imp.SetTextureSettings(s);
            imp.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Sprite>(WHITE);
    }

    public static object GetStatic(Type t, string name) =>
        t?.GetProperty(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null)
        ?? t?.GetField(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null);

    public static object GetMember(object o, string name)
    {
        if (o == null) return null;
        var t = o.GetType();
        var p = t.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (p != null) return p.GetValue(o);
        return t.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(o);
    }

    /// <summary>스크립트 파일에 이 글자들이 있나(주석 제외 대충 검사)</summary>
    public static bool CodeHas(string path, params string[] words)
    {
        if (!File.Exists(path)) return false;
        var lines = File.ReadAllLines(path);
        var sb = new System.Text.StringBuilder();
        foreach (var l in lines) { int c = l.IndexOf("//", StringComparison.Ordinal); sb.AppendLine(c >= 0 ? l.Substring(0, c) : l); }
        var code = sb.ToString();
        foreach (var w in words) if (code.IndexOf(w, StringComparison.Ordinal) < 0) return false;
        return true;
    }
}
