using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class Week5AIAssets
{
    const string ROOT = "Assets/CG2Week5AI"; // AI 에셋 패키지 루트 경로
    const string RAW = ROOT + "/Raw"; // 원본 이미지 폴더 경로
    const string BACKUP_DIR = ROOT + "/Backup"; // 백업 폴더 경로
    const string BACKUP = BACKUP_DIR + "/week5_before_ai.json"; // 백업 파일 경로
    const string MY_ART = "Assets/CG2Week5/MyArt"; // 가공된 스프라이트 출력 경로
    const string ICON_SET = "Assets/CG2Week5/Art/CG2IconSet.asset"; // 아이콘 세트 에셋 경로
    const string ICON_DIR = "Assets/CG2Week5/Art/Placeholder"; // 플레이스홀더 아이콘 경로
    const string ATLAS_DIR = "Assets/CG2Week5/Atlas"; // 아틀라스 폴더 경로
    const string ENEMY = "Assets/StarterProject/Prefabs/Enemy.prefab"; // 적 프리팹 경로
    const string PROJECTILE = "Assets/StarterProject/Prefabs/Projectile.prefab"; // 투사체 프리팹 경로
    const string PLAYER = "player", ENEMY_SLOT = "enemy", PROJECTILE_SLOT = "projectile"; // 슬롯 식별 키

    const float TOLERANCE = 0.12f; // 크로마키 배경 허용 오차
    const bool GLOBAL = true; // 전역 크로마키 제거 활성화 여부
    static readonly Color OUTLINE = new(0.08f, 0.07f, 0.1f, 1f); // 외곽선 색상

    readonly struct Job // 개별 이미지 가공 작업 정의 구조체
    {
        public readonly string raw, outName, slot; // 원본명, 출력명, 대상 슬롯
        public readonly int px, cols, rows, cell; // 목표 픽셀 크기 및 시트 분할 정보
        public readonly bool icon; // 아이콘 여부
        public Job(string raw, string outName, string slot, int px, bool icon, int cols = 1, int rows = 1, int cell = 0) // 작업 구조체 초기화
        {
            this.raw = raw; this.outName = outName; this.slot = slot; this.px = px; this.icon = icon;
            this.cols = cols; this.rows = rows; this.cell = cell;
        }
    }

    static readonly Job[] Jobs = // 가공할 AI 샘플 에셋 작업 목록
    {
        new("ai_player_knight", "ai_player_knight", PLAYER, 64, false),
        new("ai_enemy_slime", "ai_enemy_slime", ENEMY_SLOT, 48, false),
        new("ai_projectile_orb", "ai_projectile_orb", PROJECTILE_SLOT, 24, false),
        new("ai_icon_sheet_a", "ai_icon_hp", CG2IconSet.HP, 32, true, 2, 2, 0),
        new("ai_icon_sheet_a", "ai_icon_exp", CG2IconSet.EXP, 32, true, 2, 2, 1),
        new("ai_icon_sheet_a", "ai_icon_coin", CG2IconSet.COIN, 32, true, 2, 2, 2),
        new("ai_icon_sheet_a", "ai_icon_damage", CG2IconSet.DAMAGE, 32, true, 2, 2, 3),
        new("ai_icon_sheet_b", "ai_icon_firerate", CG2IconSet.FIRE_RATE, 32, true, 2, 2, 0),
        new("ai_icon_sheet_b", "ai_icon_range", CG2IconSet.RANGE, 32, true, 2, 2, 1),
        new("ai_icon_sheet_b", "ai_icon_heal", CG2IconSet.HEAL, 32, true, 2, 2, 2),
        new("ai_icon_sheet_b", "ai_icon_speed", CG2IconSet.SPEED, 32, true, 2, 2, 3),
    };

    [System.Serializable]
    class Slot { public string key; public string sprite; } // 백업용 슬롯 직렬화 클래스

    [System.Serializable]
    class Backup // 백업 데이터 직렬화 클래스
    {
        public string savedAt; // 백업 일시
        public string scene; // 백업 당시 씬 경로
        public List<Slot> slots = new(); // 저장된 스프라이트 슬롯 목록

        public string Get(string key) // 키에 해당하는 스프라이트 참조 문자열 조회
        {
            foreach (var s in slots) if (s.key == key) return s.sprite;
            return null;
        }
    }

    static bool Blocked(string title) // 플레이 모드 실행 중 여부 확인
    {
        if (!EditorApplication.isPlaying) return false;
        EditorUtility.DisplayDialog(title, "Play를 멈춘 뒤 실행하세요.", "확인");
        return true;
    }

    [MenuItem("CG2 Lab/5주차/AI 에셋 추가 — 샘플 11종 가공·교체", priority = 45)]
    static void AddMenu() // AI 에셋 일괄 가공 및 교체 메뉴 실행
    {
        const string title = "AI 에셋 추가";
        if (Blocked(title)) return;

        var missing = MissingRaws();
        if (missing.Count > 0)
        {
            EditorUtility.DisplayDialog(title, $"원본 이미지가 없습니다.\n{RAW}/\n  " + string.Join(".png\n  ", missing) + ".png", "확인");
            return;
        }

        bool hadBackup = File.Exists(BACKUP);
        if (!EditorUtility.DisplayDialog(title,
                "Player · Enemy · Projectile 스프라이트와 UI 아이콘 8종을 AI 샘플 에셋으로 교체합니다.\n\n" +
                (hadBackup
                    ? "이미 한 번 추가한 적이 있어 처음 기록한 '기존 에셋'을 그대로 유지합니다."
                    : "지금 상태를 '기존 에셋'으로 기록해 두며, '기존 에셋으로 복구'로 되돌릴 수 있습니다.") +
                $"\n\n가공 결과는 {MY_ART}/ 에 ai_*.png로 저장됩니다.",
                "추가", "취소"))
            return;

        Add();
    }

    public static bool Add() // AI 에셋 가공 및 교체 본 처리
    {
        const string title = "AI 에셋 추가";
        if (EditorApplication.isPlaying) { Debug.LogWarning("[CG2] Play를 멈춘 뒤 실행하세요."); return false; }
        var missing = MissingRaws();
        if (missing.Count > 0) { Debug.LogError($"[CG2] 원본 이미지가 없습니다: {RAW}/{string.Join(", ", missing)}"); return false; }
        bool hadBackup = File.Exists(BACKUP);

        if (!hadBackup) SaveBackup();

        var set = AssetDatabase.LoadAssetAtPath<CG2IconSet>(ICON_SET);
        bool createdSet = set == null;
        if (createdSet) set = UIBuilder.EnsureIconSet();

        var made = new Dictionary<string, Sprite>();
        var reports = new List<string>();
        try
        {
            for (int i = 0; i < Jobs.Length; i++)
            {
                var j = Jobs[i];
                EditorUtility.DisplayProgressBar(title, $"{j.outName} ({j.px}px) 가공 중…", i / (float)Jobs.Length);
                var s = ArtStudioWindow.ProcessToAsset(RawPath(j.raw), j.px, j.icon, j.cols, j.rows, j.cell,
                                                       TOLERANCE, GLOBAL, OUTLINE, j.outName, out _);
                if (s == null) { reports.Add($"⚠ {j.outName} 가공 실패"); continue; }
                made[j.slot] = s;
            }
        }
        finally { EditorUtility.ClearProgressBar(); }

        reports.Add(SetPlayer(made.GetValueOrDefault(PLAYER)));
        reports.Add(SetPrefab(ENEMY, "Enemy", made.GetValueOrDefault(ENEMY_SLOT)));
        reports.Add(SetPrefab(PROJECTILE, "Projectile", made.GetValueOrDefault(PROJECTILE_SLOT)));
        var icons = new Dictionary<string, Sprite>();
        foreach (var key in CG2IconSet.Keys) icons[key] = made.GetValueOrDefault(key);
        reports.Add(SetIcons(set, icons) + (createdSet ? " (3단계 전이라 아이콘 세트를 새로 만듦)" : ""));
        reports.Add(RebuildAtlasIfAny());

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log("[검증] 5주차 AI 에셋 추가 완료\n        " + string.Join("\n        ", reports.FindAll(r => r != null)) +
                  $"\n        기존 에셋 기록 : {BACKUP}{(hadBackup ? " (처음 기록 유지)" : " (새로 기록)")}" +
                  "\n        ── 씬을 저장(Ctrl+S)하고 Play 해서 확인 ── ① 캐릭터가 콜라이더와 맞는가 ② 바닥 위에서 잘 보이는가 ③ 가장자리에 보라 띠가 없는가");
        return true;
    }

    static List<string> MissingRaws() // 누락된 원본 이미지 파일명 목록 반환
    {
        var missing = new List<string>();
        foreach (var j in Jobs)
            if (!File.Exists(RawPath(j.raw)) && !missing.Contains(j.raw)) missing.Add(j.raw);
        return missing;
    }

    [MenuItem("CG2 Lab/5주차/AI 에셋 → 기존 에셋으로 복구", priority = 46)]
    static void RestoreMenu() // 기존 에셋으로 복구 메뉴 실행
    {
        const string title = "기존 에셋으로 복구";
        if (Blocked(title)) return;

        if (!File.Exists(BACKUP))
        {
            if (EditorUtility.DisplayDialog(title,
                    "AI 에셋을 추가하기 전 기록이 없습니다.\nStarter 플레이스홀더로 되돌리는 '되돌리기 — 4단계 에셋 교체'를 실행할까요?",
                    "실행", "취소"))
                EditorApplication.ExecuteMenuItem("CG2 Lab/5주차/되돌리기 — 4단계 에셋 교체");
            return;
        }

        var b = JsonUtility.FromJson<Backup>(File.ReadAllText(BACKUP));
        int choice = EditorUtility.DisplayDialogComplex(title,
            $"AI 에셋을 추가하기 전({b.savedAt}) 스프라이트로 되돌립니다.\n\n" +
            $"가공한 ai_*.png 파일({MY_ART})도 지울까요?",
            "복구 (파일 유지)", "취소", "복구 + ai 파일 삭제");
        if (choice == 1) return;

        Restore(choice == 2);
    }

    public static bool Restore(bool deleteFiles) // 백업 기록 기반 스프라이트 복구 처리
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("[CG2] Play를 멈춘 뒤 실행하세요."); return false; }
        if (!File.Exists(BACKUP)) { Debug.LogWarning($"[CG2] 복구 기록이 없습니다 ({BACKUP})."); return false; }
        var b = JsonUtility.FromJson<Backup>(File.ReadAllText(BACKUP));

        var lines = new List<string>();
        if (!string.IsNullOrEmpty(b.scene) && b.scene != EditorSceneManager.GetActiveScene().path)
            lines.Add($"⚠ 기록한 씬({b.scene})과 지금 씬이 다릅니다. Player는 지금 씬 기준으로 복구합니다.");

        lines.Add(SetPlayer(LoadRef(b.Get(PLAYER))));
        lines.Add(SetPrefab(ENEMY, "Enemy", LoadRef(b.Get(ENEMY_SLOT))));
        lines.Add(SetPrefab(PROJECTILE, "Projectile", LoadRef(b.Get(PROJECTILE_SLOT))));

        var set = AssetDatabase.LoadAssetAtPath<CG2IconSet>(ICON_SET);
        if (set != null)
        {
            var icons = new Dictionary<string, Sprite>();
            foreach (var key in CG2IconSet.Keys)
                icons[key] = LoadRef(b.Get(key)) ?? AssetDatabase.LoadAssetAtPath<Sprite>($"{ICON_DIR}/icon_{key}.png");
            lines.Add(SetIcons(set, icons));
        }

        if (deleteFiles)
        {
            int deleted = 0;
            foreach (var j in Jobs)
                if (AssetDatabase.DeleteAsset($"{MY_ART}/{(j.icon ? "Icons" : "Characters")}/{j.outName}.png")) deleted++;
            lines.Add($"가공 파일 {deleted}개 삭제 (MyArt/ai_*.png)");
        }

        AssetDatabase.DeleteAsset(BACKUP);
        lines.Add(RebuildAtlasIfAny());

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log("[검증] 기존 에셋으로 복구 완료\n        " + string.Join("\n        ", lines.FindAll(l => l != null)) +
                  "\n        씬을 저장(Ctrl+S)하면 복구 상태가 유지됩니다.");
        return true;
    }

    static void SaveBackup() // 현재 적용 중인 스프라이트 참조를 JSON으로 백업
    {
        var b = new Backup
        {
            savedAt = System.DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
            scene = EditorSceneManager.GetActiveScene().path,
        };
        var player = GameObject.FindGameObjectWithTag("Player");
        if (player != null && player.TryGetComponent<SpriteRenderer>(out var sr)) Add(b, PLAYER, sr.sprite);
        Add(b, ENEMY_SLOT, PrefabSprite(ENEMY));
        Add(b, PROJECTILE_SLOT, PrefabSprite(PROJECTILE));
        var set = AssetDatabase.LoadAssetAtPath<CG2IconSet>(ICON_SET);
        if (set != null) foreach (var key in CG2IconSet.Keys) Add(b, key, set.Get(key));

        Directory.CreateDirectory(BACKUP_DIR);
        File.WriteAllText(BACKUP, JsonUtility.ToJson(b, true));
        AssetDatabase.ImportAsset(BACKUP);
    }

    static void Add(Backup b, string key, Sprite s) // 백업 객체에 슬롯 항목 추가
    {
        string r = Ref(s);
        if (r != null) b.slots.Add(new Slot { key = key, sprite = r });
    }

    static string Ref(Sprite s) => // 스프라이트의 GUID 및 로컬 ID 문자열 반환
        s != null && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(s, out string guid, out long id) ? $"{guid}:{id}" : null;

    static Sprite LoadRef(string r) // GUID 및 로컬 ID 문자열로 스프라이트 에셋 로드
    {
        if (string.IsNullOrEmpty(r)) return null;
        var parts = r.Split(':');
        string path = AssetDatabase.GUIDToAssetPath(parts[0]);
        if (string.IsNullOrEmpty(path) || parts.Length < 2 || !long.TryParse(parts[1], out long id)) return null;
        foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path))
            if (o is Sprite s && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(s, out _, out long sid) && sid == id) return s;
        return null;
    }

    static string SetPlayer(Sprite s) // 씬 내 Player 오브젝트의 스프라이트 교체
    {
        if (s == null) return "Player     : ⚠ 스프라이트 없음 — 건너뜀";
        var p = GameObject.FindGameObjectWithTag("Player");
        if (p == null || !p.TryGetComponent<SpriteRenderer>(out var sr)) return "Player     : ⚠ 씬에 Player 태그 오브젝트(SpriteRenderer)가 없음";
        Undo.RecordObject(sr, "Player sprite");
        sr.sprite = s;
        return Line("Player", s, p.GetComponent<CircleCollider2D>());
    }

    static string SetPrefab(string path, string label, Sprite s) // 프리팹의 스프라이트 교체 및 저장
    {
        if (s == null) return $"{label,-10} : ⚠ 스프라이트 없음 — 건너뜀";
        var root = PrefabUtility.LoadPrefabContents(path);
        if (root == null) return $"{label,-10} : ⚠ 프리팹 없음 ({path})";
        string line;
        if (root.TryGetComponent<SpriteRenderer>(out var sr))
        {
            sr.sprite = s;
            line = Line(label, s, root.GetComponent<CircleCollider2D>());
            PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        else line = $"{label,-10} : ⚠ SpriteRenderer 없음";
        PrefabUtility.UnloadPrefabContents(root);
        return line;
    }

    static string SetIcons(CG2IconSet set, Dictionary<string, Sprite> icons) // 아이콘 세트 갱신 및 씬 내 UI 새로고침
    {
        if (set == null) return "UI 아이콘  : ⚠ 아이콘 세트 없음";
        Undo.RecordObject(set, "Icon set");
        var names = new List<string>();
        foreach (var kv in icons)
            if (kv.Value != null) { set.Set(kv.Key, kv.Value); names.Add(kv.Value.name); }
        EditorUtility.SetDirty(set);
        AssetDatabase.SaveAssets();
        foreach (var ic in Object.FindObjectsByType<CG2UIIcon>(FindObjectsInactive.Include, FindObjectsSortMode.None)) ic.Refresh();
        foreach (var shop in Object.FindObjectsByType<ShopPanel>(FindObjectsInactive.Include, FindObjectsSortMode.None)) EditorUtility.SetDirty(shop);
        return $"UI 아이콘  : {names.Count}종 → {string.Join(", ", names)}";
    }

    static string RebuildAtlasIfAny() // 기존 아틀라스가 존재하면 새 스프라이트로 재빌드
    {
        if (!AssetDatabase.IsValidFolder(ATLAS_DIR) || AssetDatabase.FindAssets("t:SpriteAtlas", new[] { ATLAS_DIR }).Length == 0) return null;
        Week5AtlasAndReview.BuildAtlases();
        return "Sprite Atlas : 기존 아틀라스가 있어 새 스프라이트로 다시 묶음";
    }

    static string RawPath(string name) => $"{RAW}/{name}.png"; // 원본 이미지 전체 경로 반환

    static Sprite PrefabSprite(string path) // 프리팹의 SpriteRenderer 스프라이트 추출
    {
        var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        return go != null && go.TryGetComponent<SpriteRenderer>(out var sr) ? sr.sprite : null;
    }

    static string Line(string label, Sprite s, CircleCollider2D col) // 스프라이트 크기 및 콜라이더 지름 비교 로그 생성
    {
        var size = s.bounds.size;
        string colTxt = col == null ? "" :
            $" · 콜라이더 지름 {col.radius * 2f:F2}" + (Mathf.Abs(size.x - col.radius * 2f) > 0.35f ? " ⚠ 크기 차이 큼" : " ✓");
        return $"{label,-10} : {s.name} {s.rect.width}×{s.rect.height}px = {size.x:F2}×{size.y:F2}유닛{colTxt}";
    }
}

public class Week5AIRawImport : AssetPostprocessor
{
    public override int GetPostprocessOrder() => 100; // 임포트 후처리 실행 순서 지정

    void OnPreprocessTexture() // Raw 폴더 원본 이미지의 자동 스프라이트 변환 방지 설정
    {
        if (!assetPath.StartsWith("Assets/CG2Week5AI/Raw/")) return;
        var ti = (TextureImporter)assetImporter;
        ti.textureType = TextureImporterType.Default;
        ti.mipmapEnabled = false;
        ti.maxTextureSize = 256;
    }
}