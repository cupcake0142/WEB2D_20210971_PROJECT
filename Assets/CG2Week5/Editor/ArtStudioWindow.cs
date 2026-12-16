using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public class ArtStudioWindow : EditorWindow
{
    const string OUT_ROOT = "Assets/CG2Week5/MyArt"; // 가공된 스프라이트 저장 최상위 경로
    const string ICON_SET = "Assets/CG2Week5/Art/CG2IconSet.asset"; // 아이콘 세트 에셋 경로

    enum Target { Player = 64, Enemy = 48, Projectile = 24, Icon = 32 } // 용도별 목표 픽셀 크기 열거형

    Texture2D _source; // 원본 AI 이미지 텍스처
    Target _target = Target.Player; // 현재 선택된 가공 용도
    int _gridCols = 1, _gridRows = 1, _cell; // 시트 분할 열, 행 및 대상 칸 인덱스
    float _tolerance = 0.12f; // 배경색 제거 허용 오차
    bool _global; // 전역 크로마키 제거 활성화 여부
    bool _outline = true; // 1px 외곽선 생성 여부
    Color _outlineColor = new(0.08f, 0.07f, 0.1f, 1f); // 외곽선 색상
    string _outName = ""; // 출력 파일명
    string _report = ""; // 가공 결과 요약 메시지

    Sprite _player, _enemy, _projectile; // 교체할 캐릭터 및 투사체 스프라이트
    readonly Dictionary<string, Sprite> _icons = new(); // 교체할 UI 아이콘 딕셔너리
    Vector2 _scroll; // 에디터 창 스크롤 위치

    static readonly GUILayoutOption OneLine = GUILayout.Height(18); // 인스펙터 필드 한 줄 높이 옵션

    [MenuItem("CG2 Lab/5주차/4. 아트 스튜디오 — AI 이미지 가공·교체", priority = 40)]
    static void Open() => GetWindow<ArtStudioWindow>("CG2 Art Studio").minSize = new Vector2(420, 560); // 아트 스튜디오 창 열기

    void OnGUI() // 에디터 창 UI 렌더링
    {
        _scroll = EditorGUILayout.BeginScrollView(_scroll);

        EditorGUILayout.LabelField("① 가공 — AI 이미지 → 게임 규격 스프라이트", EditorStyles.boldLabel);
        _source = (Texture2D)EditorGUILayout.ObjectField("원본 이미지", _source, typeof(Texture2D), false);
        _target = (Target)EditorGUILayout.EnumPopup(new GUIContent("용도 (목표 픽셀)", "Player 64 · Enemy 48 · Projectile 24 · Icon 32"), _target);
        using (new EditorGUILayout.HorizontalScope())
        {
            _gridCols = Mathf.Clamp(EditorGUILayout.IntField(new GUIContent("시트 분할 열×행", "AI가 한 장에 아이콘 여러 개를 그렸을 때"), _gridCols), 1, 8);
            _gridRows = Mathf.Clamp(EditorGUILayout.IntField(_gridRows, GUILayout.Width(40)), 1, 8);
        }
        if (_gridCols * _gridRows > 1)
            _cell = EditorGUILayout.IntSlider("가공할 칸 (0부터)", _cell, 0, _gridCols * _gridRows - 1);
        _tolerance = EditorGUILayout.Slider(new GUIContent("배경 허용 오차", "배경이 덜 지워지면 올리고, 캐릭터가 깎이면 내린다"), _tolerance, 0.02f, 0.4f);
        _global = EditorGUILayout.Toggle(new GUIContent("전역 제거 (크로마키 배경)",
            "끔: 테두리와 이어진 배경만 지운다 — 눈 흰자처럼 안쪽의 배경색은 남는다.\n" +
            "켬: 배경색과 같은 픽셀을 모두 지운다 — 다리 사이처럼 갇힌 배경도 지워진다.\n" +
            "배경을 #FF00FF 같은 캐릭터에 없는 색으로 생성했을 때만 켠다."), _global);
        _outline = EditorGUILayout.Toggle(new GUIContent("1px 외곽선", "어두운 타일맵 위에서 실루엣이 묻히지 않게 한다"), _outline);
        if (_outline) _outlineColor = EditorGUILayout.ColorField("외곽선 색", _outlineColor);
        _outName = EditorGUILayout.TextField(new GUIContent("저장 이름", "비우면 원본 이름 + 용도"), _outName);

        using (new EditorGUI.DisabledScope(_source == null))
            if (GUILayout.Button("가공해서 저장", GUILayout.Height(28))) Process();

        if (!string.IsNullOrEmpty(_report)) EditorGUILayout.HelpBox(_report, MessageType.Info);

        EditorGUILayout.Space(12);
        EditorGUILayout.LabelField("② 교체 — 게임에 적용", EditorStyles.boldLabel);
        _player = (Sprite)EditorGUILayout.ObjectField("Player", _player, typeof(Sprite), false, OneLine);
        _enemy = (Sprite)EditorGUILayout.ObjectField("Enemy (프리팹)", _enemy, typeof(Sprite), false, OneLine);
        _projectile = (Sprite)EditorGUILayout.ObjectField("Projectile (프리팹)", _projectile, typeof(Sprite), false, OneLine);
        EditorGUILayout.LabelField("UI 아이콘 (비워 두면 기존 아이콘 유지)", EditorStyles.miniBoldLabel);
        foreach (var key in CG2IconSet.Keys)
        {
            _icons.TryGetValue(key, out var s);
            _icons[key] = (Sprite)EditorGUILayout.ObjectField(key, s, typeof(Sprite), false, OneLine);
        }
        if (GUILayout.Button("폴더에서 자동 채우기 (MyArt 파일명 규칙)")) AutoFill();
        if (GUILayout.Button("교체 적용", GUILayout.Height(28))) Apply();

        EditorGUILayout.EndScrollView();
    }

    void Process() // 원본 이미지를 가공하고 결과 에셋 연결
    {
        string srcPath = AssetDatabase.GetAssetPath(_source);
        string name = string.IsNullOrWhiteSpace(_outName)
            ? $"{Path.GetFileNameWithoutExtension(srcPath)}_{_target.ToString().ToLower()}{(_gridCols * _gridRows > 1 ? "_" + _cell : "")}"
            : _outName.Trim();
        var sprite = ProcessToAsset(srcPath, (int)_target, _target == Target.Icon, _gridCols, _gridRows, _cell,
                                    _tolerance, _global, _outline ? _outlineColor : (Color?)null, name, out _report);
        EditorGUIUtility.PingObject(sprite);
        if (_target == Target.Player) _player = sprite;
        else if (_target == Target.Enemy) _enemy = sprite;
        else if (_target == Target.Projectile) _projectile = sprite;
    }

    public static Sprite ProcessToAsset(string srcPath, int targetPx, bool isIcon, int cols, int rows, int cell,
                                        float tolerance, bool global, Color? outline, string outName, out string report) // 파일 로드 및 가공 후 PNG 에셋 저장
    {
        var src = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        src.LoadImage(File.ReadAllBytes(srcPath));

        var sw = System.Diagnostics.Stopwatch.StartNew();
        var result = Pipeline(src, targetPx, cols, rows, cell, tolerance, global, outline, out var info);
        Object.DestroyImmediate(src);

        string folder = $"{OUT_ROOT}/{(isIcon ? "Icons" : "Characters")}";
        Directory.CreateDirectory(folder);
        string outPath = $"{folder}/{outName}.png";
        File.WriteAllBytes(outPath, result.EncodeToPNG());
        Object.DestroyImmediate(result);

        AssetDatabase.ImportAsset(outPath);
        ArtImport.ApplyPixelSprite(outPath, isIcon ? ArtImport.Kind.Icon : ArtImport.Kind.Character);

        report = $"저장: {outPath}\n{info}\n처리 {sw.ElapsedMilliseconds}ms";
        Debug.Log($"[검증] 아트 가공 완료 — {outPath}\n        {info.Replace("\n", "\n        ")}");
        return AssetDatabase.LoadAssetAtPath<Sprite>(outPath);
    }

    public static Texture2D Pipeline(Texture2D src, int targetPx, int cols, int rows, int cell,
                                     float tolerance, bool global, Color? outline, out string info) // 배경제거·트림·리사이즈·외곽선 픽셀 파이프라인 실행
    {
        int cw = src.width / cols, ch = src.height / rows;
        int cx = cell % cols, cy = rows - 1 - cell / cols;
        var px = src.GetPixels(cx * cw, cy * ch, cw, ch);
        int w = cw, h = ch;

        var bgColors = BorderColors(px, w, h);
        int removed = global ? GlobalRemove(px, bgColors, tolerance) : FloodRemove(px, w, h, bgColors, tolerance);
        bool hadAlpha = bgColors.Count == 0;

        int fringe = hadAlpha ? 0 : Mathf.Clamp(Mathf.RoundToInt(Mathf.Min(w, h) / (float)targetPx * 0.2f), 1, 4);
        for (int i = 0; i < fringe; i++) Erode(px, w, h);

        if (!OpaqueBounds(px, w, h, out var r))
        {
            info = "⚠ 남은 픽셀이 없습니다. 배경 허용 오차를 내리세요.";
            return new Texture2D(targetPx, targetPx, TextureFormat.RGBA32, false);
        }

        int margin = outline.HasValue ? 1 : 0;
        int inner = targetPx - margin * 2;
        float scale = Mathf.Min((float)inner / r.width, (float)inner / r.height);
        int dw = Mathf.Max(1, Mathf.RoundToInt(r.width * scale)), dh = Mathf.Max(1, Mathf.RoundToInt(r.height * scale));
        var small = BoxDownscale(px, w, r, dw, dh);

        var outPx = new Color[targetPx * targetPx];
        int ox = (targetPx - dw) / 2, oy = margin;
        for (int y = 0; y < dh; y++)
            for (int x = 0; x < dw; x++)
            {
                var c = small[y * dw + x];
                if (c.a < 0.5f) continue;
                outPx[(oy + y) * targetPx + ox + x] = Clamp01(new Color(c.r / c.a, c.g / c.a, c.b / c.a, 1f));
            }

        int outlineCount = 0;
        if (outline.HasValue) outlineCount = AddOutline(outPx, targetPx, outline.Value);

        var tex = new Texture2D(targetPx, targetPx, TextureFormat.RGBA32, false);
        tex.SetPixels(outPx);
        tex.Apply();

        info = $"원본 {src.width}×{src.height}" + (cols * rows > 1 ? $" → {cols}×{rows} 시트 중 {cell}번 칸 {w}×{h}" : "") +
               (hadAlpha ? " · 원본에 이미 알파 있음" : $" · 배경 {removed:N0}px 제거 ({(global ? "전역" : "테두리 연결")} · 대표색 {bgColors.Count}개 · 경계 {fringe}px 디프린지)") +
               $"\n내용물 {r.width}×{r.height} → {dw}×{dh}px (×{scale:F3}) · 캔버스 {targetPx}×{targetPx}" +
               (outline.HasValue ? $" · 외곽선 {outlineCount}px" : "") +
               $"\n월드 크기 {targetPx / (float)ArtImport.PPU:F2}유닛 · Size 7·1080p에서 화면 {targetPx * 1080f / 14f / ArtImport.PPU:F0}px";
        return tex;
    }

    static Color Clamp01(Color c) => new(Mathf.Clamp01(c.r), Mathf.Clamp01(c.g), Mathf.Clamp01(c.b), c.a); // 색상 채널 0~1 범위 제한

    static List<Color> BorderColors(Color[] px, int w, int h) // 테두리 영역의 주요 배경 대표색 추출
    {
        var buckets = new Dictionary<int, (Color sum, int n)>();
        int transparent = 0, total = 0;
        void Add(Color c) // 테두리 픽셀 색상 빈도 누적
        {
            total++;
            if (c.a < 0.5f) { transparent++; return; }
            int key = ((int)(c.r * 15) << 8) | ((int)(c.g * 15) << 4) | (int)(c.b * 15);
            buckets.TryGetValue(key, out var b);
            buckets[key] = (b.sum + c, b.n + 1);
        }
        for (int x = 0; x < w; x++) { Add(px[x]); Add(px[(h - 1) * w + x]); }
        for (int y = 0; y < h; y++) { Add(px[y * w]); Add(px[y * w + w - 1]); }

        var list = new List<Color>();
        if (transparent > total / 2) return list;

        var sorted = new List<(Color sum, int n)>(buckets.Values);
        sorted.Sort((a, b) => b.n.CompareTo(a.n));
        for (int i = 0; i < sorted.Count && i < 2; i++)
            if (i == 0 || sorted[i].n > total * 0.15f)
                list.Add(sorted[i].sum / sorted[i].n);
        return list;
    }

    static bool IsBg(Color c, List<Color> bg, float tol) // 배경색 유사도 판별
    {
        if (c.a < 0.5f) return true;
        foreach (var b in bg)
            if (Mathf.Abs(c.r - b.r) + Mathf.Abs(c.g - b.g) + Mathf.Abs(c.b - b.b) < tol * 3f) return true;
        return false;
    }

    static int GlobalRemove(Color[] px, List<Color> bg, float tol) // 이미지 전체에서 배경색과 유사한 픽셀 제거
    {
        if (bg.Count == 0) return 0;
        int removed = 0;
        for (int i = 0; i < px.Length; i++)
            if (IsBg(px[i], bg, tol)) { px[i] = Color.clear; removed++; }
        return removed;
    }

    static int FloodRemove(Color[] px, int w, int h, List<Color> bg, float tol) // 테두리와 연결된 배경 픽셀만 플러드 필 제거
    {
        if (bg.Count == 0) return 0;
        var seen = new bool[px.Length];
        var q = new Queue<int>();
        void Seed(int i) { if (!seen[i] && IsBg(px[i], bg, tol)) { seen[i] = true; q.Enqueue(i); } } // 탐색 시작점 큐 등록
        for (int x = 0; x < w; x++) { Seed(x); Seed((h - 1) * w + x); }
        for (int y = 0; y < h; y++) { Seed(y * w); Seed(y * w + w - 1); }

        int removed = 0;
        while (q.Count > 0)
        {
            int i = q.Dequeue();
            px[i] = Color.clear;
            removed++;
            int x = i % w, y = i / w;
            if (x > 0) Seed(i - 1);
            if (x < w - 1) Seed(i + 1);
            if (y > 0) Seed(i - w);
            if (y < h - 1) Seed(i + w);
        }
        return removed;
    }

    static void Erode(Color[] px, int w, int h) // 투명 영역과 맞닿은 외곽 픽셀 침식 제거
    {
        var kill = new List<int>();
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x;
                if (px[i].a < 0.5f) continue;
                if ((x > 0 && px[i - 1].a < 0.5f) || (x < w - 1 && px[i + 1].a < 0.5f) ||
                    (y > 0 && px[i - w].a < 0.5f) || (y < h - 1 && px[i + w].a < 0.5f))
                    kill.Add(i);
            }
        foreach (var i in kill) px[i] = Color.clear;
    }

    static bool OpaqueBounds(Color[] px, int w, int h, out RectInt r) // 불투명 픽셀의 최소 바운딩 박스 계산
    {
        int minX = w, minY = h, maxX = -1, maxY = -1;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (px[y * w + x].a >= 0.5f)
                {
                    if (x < minX) minX = x; if (x > maxX) maxX = x;
                    if (y < minY) minY = y; if (y > maxY) maxY = y;
                }
        r = new RectInt(minX, minY, maxX - minX + 1, maxY - minY + 1);
        return maxX >= 0;
    }

    static Color[] BoxDownscale(Color[] px, int w, RectInt r, int dw, int dh) // 알파 가중 영역 평균 기반 이미지 축소
    {
        var o = new Color[dw * dh];
        float sx = (float)r.width / dw, sy = (float)r.height / dh;
        for (int y = 0; y < dh; y++)
            for (int x = 0; x < dw; x++)
            {
                int x0 = r.x + Mathf.FloorToInt(x * sx), x1 = r.x + Mathf.Max(Mathf.FloorToInt((x + 1) * sx), Mathf.FloorToInt(x * sx) + 1);
                int y0 = r.y + Mathf.FloorToInt(y * sy), y1 = r.y + Mathf.Max(Mathf.FloorToInt((y + 1) * sy), Mathf.FloorToInt(y * sy) + 1);
                float R = 0, G = 0, B = 0, A = 0; int n = 0;
                for (int yy = y0; yy < y1; yy++)
                    for (int xx = x0; xx < x1; xx++)
                    {
                        var c = px[yy * w + xx];
                        R += c.r * c.a; G += c.g * c.a; B += c.b * c.a; A += c.a; n++;
                    }
                o[y * dw + x] = n == 0 ? Color.clear : new Color(R / n, G / n, B / n, A / n);
            }
        return o;
    }

    static int AddOutline(Color[] px, int s, Color c) // 불투명 픽셀 주위에 1px 외곽선 추가
    {
        var add = new List<int>();
        for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                if (px[y * s + x].a > 0f) continue;
                bool near = (x > 0 && px[y * s + x - 1].a > 0f) || (x < s - 1 && px[y * s + x + 1].a > 0f) ||
                            (y > 0 && px[(y - 1) * s + x].a > 0f) || (y < s - 1 && px[(y + 1) * s + x].a > 0f);
                if (near) add.Add(y * s + x);
            }
        foreach (var i in add) px[i] = c;
        return add.Count;
    }

    void AutoFill() // MyArt 폴더의 스프라이트 자동 검색 및 슬롯 할당
    {
        foreach (var guid in AssetDatabase.FindAssets("t:Sprite", new[] { OUT_ROOT }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            string n = Path.GetFileNameWithoutExtension(path).ToLower();
            var s = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (path.Contains("/Characters/"))
            {
                if (n.Contains("player")) _player = s;
                else if (n.Contains("enemy") || n.Contains("monster") || n.Contains("slime")) _enemy = s;
                else if (n.Contains("projectile") || n.Contains("bullet")) _projectile = s;
            }
            else if (path.Contains("/Icons/"))
                foreach (var key in CG2IconSet.Keys)
                    if (n.Contains(key)) _icons[key] = s;
        }
        Repaint();
    }

    void Apply() // 가공된 스프라이트와 아이콘을 게임 오브젝트 및 프리팹에 적용
    {
        if (EditorApplication.isPlaying) { EditorUtility.DisplayDialog("교체 적용", "Play를 멈춘 뒤 실행하세요.", "확인"); return; }
        var log = new List<string>();

        if (_player != null)
        {
            var p = GameObject.FindGameObjectWithTag("Player");
            if (p != null && p.TryGetComponent<SpriteRenderer>(out var sr))
            {
                Undo.RecordObject(sr, "Player sprite");
                sr.sprite = _player;
                log.Add(Line("Player", _player, p.GetComponent<CircleCollider2D>()));
            }
        }
        if (_enemy != null) log.Add(SwapPrefab("Assets/StarterProject/Prefabs/Enemy.prefab", "Enemy", _enemy));
        if (_projectile != null) log.Add(SwapPrefab("Assets/StarterProject/Prefabs/Projectile.prefab", "Projectile", _projectile));

        var set = AssetDatabase.LoadAssetAtPath<CG2IconSet>(ICON_SET);
        int iconCount = 0;
        if (set != null)
        {
            Undo.RecordObject(set, "Icon set");
            foreach (var kv in _icons)
                if (kv.Value != null) { set.Set(kv.Key, kv.Value); iconCount++; }
            EditorUtility.SetDirty(set);
            AssetDatabase.SaveAssets();
            foreach (var ic in Object.FindObjectsByType<CG2UIIcon>(FindObjectsInactive.Include, FindObjectsSortMode.None)) ic.Refresh();
            foreach (var shop in Object.FindObjectsByType<ShopPanel>(FindObjectsInactive.Include, FindObjectsSortMode.None)) EditorUtility.SetDirty(shop);
        }
        log.Add($"UI 아이콘 {iconCount}종 교체 → CG2IconSet (HUD·레벨업·상점 공통)");

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log("[검증] 에셋 교체 완료\n        " + string.Join("\n        ", log) +
                  "\n        ── Play 해서 확인 ── ① 캐릭터가 콜라이더와 맞는 크기인가 ② 가장자리에 흰 띠(halo)가 없는가");
    }

    static string SwapPrefab(string path, string label, Sprite s) // 프리팹의 스프라이트 교체 및 저장
    {
        var root = PrefabUtility.LoadPrefabContents(path);
        if (root == null) return $"{label} : ⚠ 프리팹 없음 ({path})";
        var sr = root.GetComponent<SpriteRenderer>();
        sr.sprite = s;
        string line = Line(label, s, root.GetComponent<CircleCollider2D>());
        PrefabUtility.SaveAsPrefabAsset(root, path);
        PrefabUtility.UnloadPrefabContents(root);
        return line;
    }

    static string Line(string label, Sprite s, CircleCollider2D col) // 스프라이트 크기와 콜라이더 지름 비교 로그 생성
    {
        var size = s.bounds.size;
        var ti = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(s)) as TextureImporter;
        string spec = ti == null ? "" :
            $" · PPU {ti.spritePixelsPerUnit} · {ti.filterMode}" + (ti.filterMode != FilterMode.Point || ti.spritePixelsPerUnit != ArtImport.PPU ? " ⚠ 규격 불일치" : "");
        string colTxt = col == null ? "" :
            $" · 콜라이더 지름 {col.radius * 2f * col.transform.lossyScale.x:F2}" +
            (Mathf.Abs(size.x - col.radius * 2f) > 0.35f ? " ⚠ 크기 차이 큼" : " ✓");
        return $"{label,-10} : {s.name} {s.rect.width}×{s.rect.height}px = {size.x:F2}×{size.y:F2}유닛{spec}{colTxt}";
    }
}