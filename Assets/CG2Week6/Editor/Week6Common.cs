using System.IO;
using UnityEngine;

public static class Week6Common
{
    const string STORE = "Library/CG2Week6"; // 측정 결과 로컬 저장 경로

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

    public static string PathOf(Transform t) // 하이어라키 전체 경로 문자열 반환
    {
        string p = t.name;
        for (var x = t.parent; x != null; x = x.parent) p = x.name + "/" + p;
        return p;
    }

    public static Transform Find(string path) // 비활성 오브젝트까지 경로로 검색
    {
        int slash = path.IndexOf('/');
        string root = slash < 0 ? path : path.Substring(0, slash);
        foreach (var go in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
        {
            if (go.name != root) continue;
            if (slash < 0) return go.transform;
            var t = go.transform.Find(path.Substring(slash + 1));
            if (t != null) return t;
        }
        return null;
    }

    public static int[] LightTargets(UnityEngine.Rendering.Universal.Light2D l) // 2D 조명이 적용되는 Sorting Layer ID 목록 반환
    {
        var p = new UnityEditor.SerializedObject(l).FindProperty("m_ApplyToSortingLayers");
        var ids = new int[p.arraySize];
        for (int i = 0; i < ids.Length; i++) ids[i] = p.GetArrayElementAtIndex(i).intValue;
        return ids;
    }

    public static void SetLightTargets(UnityEngine.Rendering.Universal.Light2D l, System.Collections.Generic.IList<int> ids) // 2D 조명의 대상 Sorting Layer 목록 설정
    {
        var so = new UnityEditor.SerializedObject(l);
        var p = so.FindProperty("m_ApplyToSortingLayers");
        p.arraySize = ids.Count;
        for (int i = 0; i < ids.Count; i++) p.GetArrayElementAtIndex(i).intValue = ids[i];
        so.ApplyModifiedProperties();
    }

    public static UnityEngine.Rendering.Universal.Light2D GlobalLightFor(int layerId) // 특정 Sorting Layer를 비추는 전역 조명 검색
    {
        foreach (var l in Object.FindObjectsByType<UnityEngine.Rendering.Universal.Light2D>(FindObjectsSortMode.None))
            if (l.lightType == UnityEngine.Rendering.Universal.Light2D.LightType.Global &&
                System.Array.IndexOf(LightTargets(l), layerId) >= 0) return l;
        return null;
    }

    public static GameObject FindRoot(string name) // 활성 씬의 최상위 루트 오브젝트 검색
    {
        foreach (var go in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
            if (go.name == name) return go;
        return null;
    }
}