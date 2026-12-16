using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

public static class Week6Font
{
    const string DIR = "Assets/CG2Week6/Fonts"; // 폰트 폴더 경로
    const string TTF = DIR + "/Galmuri11.ttf"; // 원본 트루타입 폰트 경로
    const string ASSET = DIR + "/Galmuri11 SDF.asset"; // 생성된 TMP 폰트 에셋 경로

    static readonly Dictionary<string, (string ko, string en)> Labels = new() // 한글 및 영문 UI 라벨 매핑 딕셔너리
    {
        { "Canvas_HUD_Dynamic/ShopButton/Label",                  ("상점 [Tab]", "SHOP [Tab]") },
        { "Canvas_Popup/ShopPanel/Window/Title",                  ("상점", "SHOP") },
        { "Canvas_Popup/ShopPanel/Window/CloseButton/Label",      ("닫기 [Tab]", "CLOSE [Tab]") },
        { "Canvas_Popup/GameOverPanel/RestartBtn/T",              ("다시 시작", "Restart") },
    };

    [MenuItem("CG2 Lab/6주차/3-1. 한글 폰트 에셋 만들기 (갈무리11 · OFL)", priority = 31)]
    public static TMP_FontAsset Create() // 갈무리11 Dynamic TMP 폰트 에셋 생성
    {
        var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(ASSET);
        if (existing != null) { AddFallback(existing); Report(existing, "이미 있음"); return existing; }

        var font = AssetDatabase.LoadAssetAtPath<Font>(TTF);
        if (font == null)
        {
            EditorUtility.DisplayDialog("한글 폰트", $"{TTF}가 없습니다. 6주차 패키지를 다시 임포트하세요.", "확인");
            return null;
        }
        var fa = TMP_FontAsset.CreateFontAsset(font, 44, 5, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
        fa.name = "Galmuri11 SDF";
        AssetDatabase.CreateAsset(fa, ASSET);
        fa.atlasTextures[0].name = "Galmuri11 SDF Atlas";
        AssetDatabase.AddObjectToAsset(fa.atlasTextures[0], fa);
        fa.material.name = "Galmuri11 SDF Material";
        AssetDatabase.AddObjectToAsset(fa.material, fa);

        var chars = "";
        foreach (var kv in Labels.Values) chars += kv.ko;
        fa.TryAddCharacters(chars + "0123456789 []:.%+-");
        EditorUtility.SetDirty(fa);
        AssetDatabase.SaveAssets();

        AddFallback(fa);
        Report(fa, "생성");
        return fa;
    }

    static void AddFallback(TMP_FontAsset fa) // 기본 TMP 폰트의 Fallback 목록에 한글 폰트 등록
    {
        var def = TMP_Settings.defaultFontAsset;
        if (def == null) return;
        def.fallbackFontAssetTable ??= new List<TMP_FontAsset>();
        if (!def.fallbackFontAssetTable.Contains(fa))
        {
            def.fallbackFontAssetTable.Add(fa);
            EditorUtility.SetDirty(def);
            AssetDatabase.SaveAssets();
        }
    }

    static void Report(TMP_FontAsset fa, string what) // 폰트 에셋 생성 및 등록 결과 로그 출력
    {
        var ttf = new FileInfo(TTF);
        Debug.Log($"[검증] 한글 폰트 에셋 {what} — {ASSET}\n" +
                  $"        원본 {Path.GetFileName(TTF)} {ttf.Length / 1024f / 1024f:F2} MB · 샘플링 {fa.faceInfo.pointSize}pt · 아틀라스 {fa.atlasWidth}×{fa.atlasHeight} · {fa.atlasPopulationMode}\n" +
                  $"        기본 폰트 '{TMP_Settings.defaultFontAsset?.name}'의 Fallback에 등록 ✓ (영문 폰트에서도 한글이 나온다)\n" +
                  "        ── 다음 ── 3-2. 픽셀 폰트로 통일 · 고정 문구 한글화");
    }

    [MenuItem("CG2 Lab/6주차/3-2. 픽셀 폰트로 통일 · 고정 문구 한글화", priority = 32)]
    public static void ApplyToScene() // 씬 내 모든 TMP 텍스트에 픽셀 폰트 및 한글 문구 적용
    {
        if (EditorApplication.isPlaying) { EditorUtility.DisplayDialog("폰트", "Play를 멈춘 뒤 실행하세요.", "확인"); return; }
        var fa = Create();
        if (fa == null) return;

        int n = 0;
        foreach (var t in Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            Undo.RecordObject(t, "폰트");
            t.font = fa;
            t.fontSharedMaterial = fa.material;
            n++;
        }
        int ko = SetLabels(korean: true);
        EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        Debug.Log($"[검증] 픽셀 폰트 통일 — TMP 글자 {n}개 → {fa.name} · 고정 문구 {ko}개 한글화\n" +
                  "        ── Play 해서 확인 ── 상점 버튼·창 제목이 한글로, 숫자·영문도 같은 픽셀 서체로 보이는가\n" +
                  "        ※ 레벨업 카드·상점 품목·점수 문구는 스크립트가 실행 중에 채운다 → 과제: LevelUpPanel.cs · ShopPanel.cs · HUD.cs의 문자열을 한글로");
    }

    public static int SetLabels(bool korean) // 지정된 UI 경로의 고정 텍스트를 한국어 또는 영어로 전환
    {
        int n = 0;
        foreach (var kv in Labels)
        {
            var t = Week6Common.Find(kv.Key);
            if (t == null || !t.TryGetComponent<TMP_Text>(out var text)) continue;
            Undo.RecordObject(text, "문구");
            text.text = korean ? kv.Value.ko : kv.Value.en;
            n++;
        }
        return n;
    }

    [MenuItem("CG2 Lab/6주차/되돌리기 — 3단계 폰트 (기본 영문 폰트로)", priority = 92)]
    static void Revert() // 기본 영문 폰트와 영문 문구로 복원
    {
        if (EditorApplication.isPlaying) return;
        var def = TMP_Settings.defaultFontAsset;
        int n = 0;
        foreach (var t in Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            Undo.RecordObject(t, "폰트 되돌리기");
            t.font = def;
            t.fontSharedMaterial = def.material;
            n++;
        }
        SetLabels(korean: false);
        var fa = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(ASSET);
        if (fa != null && def.fallbackFontAssetTable != null && def.fallbackFontAssetTable.Remove(fa))
        {
            EditorUtility.SetDirty(def);
            AssetDatabase.SaveAssets();
        }
        EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        Debug.Log($"[검증] 폰트 되돌리기 — TMP 글자 {n}개 → {def.name} · 고정 문구 영문 복귀 · Fallback 등록 해제 (폰트 에셋 파일은 남긴다)");
    }
}