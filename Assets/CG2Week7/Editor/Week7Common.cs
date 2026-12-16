using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

public static class Week7Common
{
    const string STORE = "Library/CG2Week7"; // 측정 결과 로컬 저장 경로
    public const string ROOT = "Assets/CG2Week7"; // 7주차 에셋 루트 경로
    public const string MENU = "CG2 Lab/7주차/"; // 7주차 상단 메뉴 경로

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

    public static void SetNormalMap(Light2D l, Light2D.NormalMapQuality q, float distance = -1) // 조명의 노멀 맵 품질 및 거리 직렬화 속성 수정
    {
        var so = new SerializedObject(l);
        so.FindProperty("m_NormalMapQuality").intValue = (int)q;
        if (distance > 0) so.FindProperty("m_NormalMapDistance").floatValue = distance;
        so.ApplyModifiedProperties();
    }

    public static string TargetNames(Light2D l) // 조명이 비추는 Sorting Layer 이름 목록 반환
    {
        var p = new SerializedObject(l).FindProperty("m_ApplyToSortingLayers");
        var names = new string[p.arraySize];
        for (int i = 0; i < names.Length; i++) names[i] = SortingLayer.IDToName(p.GetArrayElementAtIndex(i).intValue);
        return string.Join("·", names);
    }

    public static void RefreshLights() // 편집 모드 Light2D 메시 강제 갱신
    {
        var m = typeof(Light2D).GetMethod("UpdateMesh",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public,
            null, new[] { typeof(bool) }, null);
        if (m == null) return;
        foreach (var l in Object.FindObjectsByType<Light2D>(FindObjectsSortMode.None))
            if (l.lightType != Light2D.LightType.Global) m.Invoke(l, new object[] { true });
    }

    public static Texture2D Capture(Camera cam, int w, int h) // 카메라 화면을 sRGB 텍스처로 렌더링하여 반환
    {
        var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var prev = cam.targetTexture;
        cam.aspect = (float)w / h;
        cam.targetTexture = rt;
        cam.Render();
        cam.targetTexture = prev;
        cam.ResetAspect();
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

    public static Vector2Int WorldToPixel(Camera cam, Vector2 world, int w, int h) // 월드 좌표를 픽셀 좌표로 변환
    {
        float halfH = cam.orthographicSize, halfW = halfH * w / h;
        Vector2 c = cam.transform.position;
        return new Vector2Int(Mathf.FloorToInt((world.x - c.x + halfW) / (2 * halfW) * w),
                              Mathf.FloorToInt((world.y - c.y + halfH) / (2 * halfH) * h));
    }

    public static float Gray(Color32 c) => (0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b); // 픽셀 색상의 상대 휘도 계산

    public static Transform FindInScene(string name) // 활성 씬 내 루트 및 직계 자식 오브젝트 검색
    {
        foreach (var go in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
        {
            if (go.name == name) return go.transform;
            var t = go.transform.Find(name);
            if (t != null) return t;
        }
        return null;
    }
}