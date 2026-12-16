#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;   // Light2D

public static class CG2ProjectSetup
{
    const int TARGET_PPU = 64;
    const string BACKUP_PATH = "Assets/CG2Week4/ppu_backup.json";

    static readonly string[] SEARCH_FOLDERS =
    {
        "Assets/StarterProject/Art",
        "Assets/Sprites",
        "Assets/CG2Week4/Art",
    };

    static readonly string[] SORTING_LAYERS = { "Ground", "Wall", "Entity", "FX" };

    [MenuItem("CG2 Lab/4주차 준비/1. 스프라이트 PPU 64로 통일", priority = 0)]
    public static void UnifyPixelsPerUnit() // 스프라이트 PPU를 64로 일괄 통일
    {
        var targets = CollectSpriteImporters();
        if (targets.Count == 0)
        {
            EditorUtility.DisplayDialog("PPU 통일",
                "스프라이트를 찾지 못했습니다.\n\n" + string.Join("\n", SEARCH_FOLDERS), "확인");
            return;
        }

        int needChange = 0;
        foreach (var ti in targets) if (!Mathf.Approximately(ti.spritePixelsPerUnit, TARGET_PPU)) needChange++;

        if (needChange == 0)
        {
            Debug.Log($"[CG2 4주차] 스프라이트 {targets.Count}장 모두 이미 PPU {TARGET_PPU}입니다. 변경 없음.");
            return;
        }

        if (!EditorUtility.DisplayDialog("PPU 64로 통일",
                $"스프라이트 {targets.Count}장 중 {needChange}장의 PPU를 {TARGET_PPU}로 바꿉니다.\n\n" +
                "게임 속 캐릭터가 약 1.56배 커지지만, 콜라이더와 크기가 맞아떨어져\n" +
                "히트박스가 오히려 정확해집니다.\n\n" +
                "변경 전 값은 백업되며 '되돌리기' 메뉴로 원복할 수 있습니다.",
                "통일하기", "취소"))
            return;

        var backup = new PpuBackup();
        int changed = 0;

        try
        {
            for (int i = 0; i < targets.Count; i++)
            {
                var ti = targets[i];
                EditorUtility.DisplayProgressBar("PPU 통일", ti.assetPath, (i + 1f) / targets.Count);
                if (Mathf.Approximately(ti.spritePixelsPerUnit, TARGET_PPU)) continue;

                backup.entries.Add(new PpuEntry { path = ti.assetPath, ppu = ti.spritePixelsPerUnit });
                ti.spritePixelsPerUnit = TARGET_PPU;
                ti.SaveAndReimport();
                changed++;
            }
        }
        finally { EditorUtility.ClearProgressBar(); }

        WriteBackup(backup);
        AssetDatabase.Refresh();

        Debug.Log($"[검증] PPU 통일 완료 — {changed}장 변경 / 전체 {targets.Count}장\n" +
                  $"        {VerifyPpuLine()}\n" +
                  $"        백업 → {BACKUP_PATH}");
    }

    [MenuItem("CG2 Lab/4주차 준비/2. Sorting Layer 등록", priority = 1)]
    public static void EnsureSortingLayers() // 프로젝트 Sorting Layer 순서 정렬 및 등록
    {
        var tagManager = new SerializedObject(
            AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        var layers = tagManager.FindProperty("m_SortingLayers");

        var existing = new List<(string name, int id)>();
        for (int i = 0; i < layers.arraySize; i++)
        {
            var e = layers.GetArrayElementAtIndex(i);
            existing.Add((e.FindPropertyRelative("name").stringValue,
                          e.FindPropertyRelative("uniqueID").intValue));
        }
        string before = string.Join(" → ", existing.ConvertAll(e => e.name));

        var ours = new HashSet<string>(SORTING_LAYERS);
        var desired = new List<(string name, int id)>();

        foreach (var n in new[] { "Ground", "Wall" }) desired.Add(Resolve(existing, n));
        foreach (var e in existing) if (!ours.Contains(e.name)) desired.Add(e);
        foreach (var n in new[] { "Entity", "FX" }) desired.Add(Resolve(existing, n));

        layers.arraySize = desired.Count;
        for (int i = 0; i < desired.Count; i++)
        {
            var e = layers.GetArrayElementAtIndex(i);
            e.FindPropertyRelative("name").stringValue = desired[i].name;
            e.FindPropertyRelative("uniqueID").intValue = desired[i].id;
        }

        tagManager.ApplyModifiedProperties();
        AssetDatabase.SaveAssets();

        int total = Object.FindObjectsByType<Light2D>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
        int fixedCount = CG2Diagnostics.RepairAllLight2DTargetLayers();

        string lightLine = total == 0
            ? "이 씬에는 2D 조명이 없습니다 — 정상 (조명이 없으면 스프라이트가 그냥 보입니다)"
            : fixedCount == 0
                ? $"Light2D {total}개 — 이미 새 레이어를 비추고 있어 변경 없음"
                : $"Light2D {total}개 중 {fixedCount}개에 빠진 레이어를 추가했습니다";

        Debug.Log($"[검증] Sorting Layer 정렬 완료\n" +
                  $"        이전 : {before}\n" +
                  $"        이후 : {string.Join(" → ", CurrentSortingLayerNames())}\n" +
                  "        뒤에 있을수록 위에 그려집니다. Ground·Wall이 Default보다 앞이면 정상입니다.\n" +
                  "        (이 순서면 레이어 이동을 깜빡해도 캐릭터가 타일맵에 묻히지 않습니다)\n" +
                  $"        {lightLine}\n" +
                  "        ※ 다른 씬은 열었을 때 이 메뉴를 다시 실행하세요. 열려 있는 씬만 갱신됩니다.");
    }

    static (string, int) Resolve(List<(string name, int id)> existing, string name) // 기존 레이어 ID 유지 또는 신규 생성
    {
        foreach (var e in existing) if (e.name == name) return e;
        return (name, StableId(name));
    }

    [MenuItem("CG2 Lab/4주차 준비/3. 기존 오브젝트를 Entity·FX 레이어로 이동", priority = 2)]
    public static void MigrateExistingRenderers() // Default 레이어 렌더러를 Entity 및 FX로 이동
    {
        int scene = 0;
        foreach (var sr in Object.FindObjectsByType<SpriteRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (sr.sortingLayerName != "Default") continue;
            Undo.RecordObject(sr, "CG2 Sorting Layer 이동");
            sr.sortingLayerName = LayerFor(sr.gameObject.tag);
            EditorUtility.SetDirty(sr);
            scene++;
        }

        int prefabs = MigratePrefabs();
        if (prefabs > 0) AssetDatabase.SaveAssets();

        Debug.Log($"[검증] Sorting Layer 이동 — 씬 오브젝트 {scene}개 · 프리팹 {prefabs}개\n" +
                  "        sortingOrder 값은 변경하지 않았습니다 (Player 2 > Enemy 1 순서 유지).");
    }

    static string LayerFor(string tag) => tag == "Projectile" ? "FX" : "Entity"; // 태그 기반 대상 레이어 결정

    static int MigratePrefabs() // 프리팹 내 SpriteRenderer 레이어 일괄 이동
    {
        const string dir = "Assets/StarterProject/Prefabs";
        if (!AssetDatabase.IsValidFolder(dir)) return 0;

        int moved = 0;
        foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { dir }))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (go == null) continue;

            bool dirty = false;
            foreach (var sr in go.GetComponentsInChildren<SpriteRenderer>(true))
            {
                if (sr.sortingLayerName != "Default") continue;
                sr.sortingLayerName = LayerFor(go.tag);
                dirty = true;
            }
            if (!dirty) continue;

            EditorUtility.SetDirty(go);
            moved++;
        }
        return moved;
    }

    [MenuItem("CG2 Lab/4주차 준비/되돌리기 — PPU 원래대로", priority = 40)]
    public static void RestorePixelsPerUnit() // 백업된 PPU 수치 복원
    {
        var backup = ReadBackup();
        if (backup == null || backup.entries.Count == 0)
        {
            EditorUtility.DisplayDialog("PPU 되돌리기", $"백업이 없습니다.\n{BACKUP_PATH}", "확인");
            return;
        }

        int restored = 0;
        try
        {
            for (int i = 0; i < backup.entries.Count; i++)
            {
                var e = backup.entries[i];
                EditorUtility.DisplayProgressBar("PPU 되돌리기", e.path, (i + 1f) / backup.entries.Count);
                if (AssetImporter.GetAtPath(e.path) is not TextureImporter ti) continue;
                ti.spritePixelsPerUnit = e.ppu;
                ti.SaveAndReimport();
                restored++;
            }
        }
        finally { EditorUtility.ClearProgressBar(); }

        AssetDatabase.DeleteAsset(BACKUP_PATH);
        AssetDatabase.Refresh();
        Debug.Log($"[검증] PPU 되돌리기 완료 — {restored}장 복원, 백업 파일 삭제.");
    }

    [MenuItem("CG2 Lab/4주차 준비/현재 상태 점검", priority = 41)]
    public static void Diagnose() // PPU, 레이어, 패키지 설치 상태 출력
    {
        Debug.Log("[CG2 4주차] 상태 점검\n" +
                  $"        PPU        : {VerifyPpuLine()}\n" +
                  $"        Sorting    : {string.Join(" → ", CurrentSortingLayerNames())}\n" +
                  $"        Cinemachine: {(HasCinemachine() ? "설치됨" : "미설치 — Package Manager에서 Cinemachine 설치 필요")}\n" +
                  $"        Tilemap Extras: {(HasTilemapExtras() ? "설치됨 (Rule Tile 사용 가능)" : "미설치")}");
    }

    static List<TextureImporter> CollectSpriteImporters() // 지정 폴더 내 모든 스프라이트 임포터 수집
    {
        var result = new List<TextureImporter>();
        var folders = new List<string>();
        foreach (var f in SEARCH_FOLDERS) if (AssetDatabase.IsValidFolder(f)) folders.Add(f);
        if (folders.Count == 0) return result;

        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", folders.ToArray()))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            if (AssetImporter.GetAtPath(path) is TextureImporter ti &&
                ti.textureType == TextureImporterType.Sprite)
                result.Add(ti);
        }
        return result;
    }

    static string VerifyPpuLine() // 현재 스프라이트 PPU 분포 요약 문자열 생성
    {
        var counts = new Dictionary<int, int>();
        foreach (var ti in CollectSpriteImporters())
        {
            int ppu = Mathf.RoundToInt(ti.spritePixelsPerUnit);
            counts[ppu] = counts.TryGetValue(ppu, out var c) ? c + 1 : 1;
        }
        if (counts.Count == 0) return "스프라이트 없음";

        var parts = new List<string>();
        foreach (var kv in counts) parts.Add($"PPU {kv.Key} × {kv.Value}장");
        return string.Join(" · ", parts) + (counts.Count == 1 && counts.ContainsKey(TARGET_PPU) ? "  ✓ 통일됨" : "  ← 통일 필요");
    }

    static List<string> CurrentSortingLayerNames() // 등록된 Sorting Layer 이름 목록 조회
    {
        var names = new List<string>();
        foreach (var l in SortingLayer.layers) names.Add(l.name);
        return names;
    }

    static int StableId(string s) // 문자열 기반 결정적 고유 ID 생성
    {
        unchecked
        {
            int h = 17;
            foreach (char c in s) h = h * 31 + c;
            return h == 0 ? 1 : h & 0x7FFFFFFF;
        }
    }

    static bool HasCinemachine() => PackageInstalled("com.unity.cinemachine"); // Cinemachine 설치 여부 확인
    static bool HasTilemapExtras() => PackageInstalled("com.unity.2d.tilemap.extras"); // Tilemap Extras 설치 여부 확인

    static bool PackageInstalled(string id) // manifest.json에서 패키지 설치 여부 검사
    {
        const string manifest = "Packages/manifest.json";
        return System.IO.File.Exists(manifest) && System.IO.File.ReadAllText(manifest).Contains($"\"{id}\"");
    }

    [System.Serializable] class PpuEntry { public string path; public float ppu; }
    [System.Serializable] class PpuBackup { public List<PpuEntry> entries = new(); }

    static void WriteBackup(PpuBackup backup) // PPU 백업 JSON 파일 저장
    {
        var dir = System.IO.Path.GetDirectoryName(BACKUP_PATH);
        if (!System.IO.Directory.Exists(dir)) System.IO.Directory.CreateDirectory(dir);
        System.IO.File.WriteAllText(BACKUP_PATH, JsonUtility.ToJson(backup, true));
        AssetDatabase.ImportAsset(BACKUP_PATH);
    }

    static PpuBackup ReadBackup() // PPU 백업 JSON 파일 로드
    {
        if (!System.IO.File.Exists(BACKUP_PATH)) return null;
        return JsonUtility.FromJson<PpuBackup>(System.IO.File.ReadAllText(BACKUP_PATH));
    }
}
#endif