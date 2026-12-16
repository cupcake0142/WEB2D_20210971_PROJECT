#if UNITY_EDITOR
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.Tilemaps;

/// <summary>
/// "캐릭터가 안 보인다" 같은 증상의 원인을 한 번에 찾기 위한 진단 도구.
/// </summary>
public static class CG2Diagnostics
{
    [MenuItem("CG2 Lab/진단 — 왜 안 보이는지 찍어보기", priority = 200)]
    public static void Dump() // 렌더링 및 씬 상태 진단 출력
    {
        var sb = new StringBuilder();
        sb.AppendLine("═══ CG2 진단 ═══");

        sb.AppendLine("\n[Sorting Layer] 아래로 갈수록 위에 그려진다");
        var layers = SortingLayer.layers;
        for (int i = 0; i < layers.Length; i++)
            sb.AppendLine($"    {i}  {layers[i].name,-10} (id {layers[i].id})");

        var cam = Camera.main;
        if (cam == null) sb.AppendLine("\n[카메라] MainCamera 없음 ⚠");
        else
        {
            float halfH = cam.orthographicSize;
            float halfW = halfH * cam.aspect;
            sb.AppendLine($"\n[카메라] {cam.name}  pos {cam.transform.position}  " +
                          $"ortho {cam.orthographic}  size {cam.orthographicSize}");
            sb.AppendLine($"    보이는 범위  X [{cam.transform.position.x - halfW:F1} … {cam.transform.position.x + halfW:F1}]  " +
                          $"Y [{cam.transform.position.y - halfH:F1} … {cam.transform.position.y + halfH:F1}]");
            sb.AppendLine($"    Culling Mask {cam.cullingMask}  ({MaskNames(cam.cullingMask)})");
            sb.AppendLine($"    Clip  near {cam.nearClipPlane}  far {cam.farClipPlane}  " +
                          $"→ 스프라이트까지 깊이 {Mathf.Abs(cam.transform.position.z):F1} " +
                          $"{(cam.farClipPlane > Mathf.Abs(cam.transform.position.z) && cam.nearClipPlane < Mathf.Abs(cam.transform.position.z) ? "✓ 범위 안" : "⚠ 범위 밖 — 아무것도 안 그려진다")}");
            sb.AppendLine($"    Clear {cam.clearFlags}  배경색 {cam.backgroundColor}  depth {cam.depth}");
        }

        var player = GameObject.FindGameObjectWithTag("Player");
        sb.AppendLine("\n[플레이어]");
        if (player == null) sb.AppendLine("    씬에 'Player' 태그 오브젝트가 없다 ⚠");
        else
        {
            var sr = player.GetComponent<SpriteRenderer>();
            sb.AppendLine($"    {player.name}  pos {player.transform.position}  " +
                          $"scale {player.transform.localScale}  activeInHierarchy {player.activeInHierarchy}");
            sb.AppendLine($"    GameObject Layer : {LayerMask.LayerToName(player.layer)} ({player.layer})");
            if (sr == null) sb.AppendLine("    SpriteRenderer 없음 ⚠");
            else
            {
                sb.AppendLine($"    SpriteRenderer  enabled {sr.enabled}  " +
                              $"sprite {(sr.sprite != null ? sr.sprite.name : "없음 ⚠")}  " +
                              $"color {sr.color}");
                sb.AppendLine($"    Sorting  layer '{sr.sortingLayerName}' (index {IndexOf(sr.sortingLayerName)})  " +
                              $"order {sr.sortingOrder}");
                sb.AppendLine($"    Material {MatInfo(sr.sharedMaterial)}");
                sb.AppendLine($"    화면상 크기  {sr.bounds.size}  월드 bounds {sr.bounds}");
                if (cam != null) sb.AppendLine($"    카메라 시야 안인가 : {InView(cam, sr.bounds)}");
            }
        }

        sb.AppendLine("\n[Tilemap]");
        var maps = Object.FindObjectsByType<TilemapRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        if (maps.Length == 0) sb.AppendLine("    씬에 타일맵 없음");
        foreach (var r in maps)
        {
            var tm = r.GetComponent<Tilemap>();
            sb.AppendLine($"    {Path(r.transform)}");
            sb.AppendLine($"        layer '{r.sortingLayerName}' (index {IndexOf(r.sortingLayerName)})  " +
                          $"order {r.sortingOrder}  enabled {r.enabled}  mode {r.mode}");
            sb.AppendLine($"        Material {MatInfo(r.sharedMaterial)}");
            if (tm != null)
            {
                var b = tm.localBounds;
                var o = r.transform.position;
                sb.AppendLine($"        cellSize {tm.layoutGrid.cellSize}  " +
                              $"셀 {tm.cellBounds.min}~{tm.cellBounds.max}  타일 {tm.GetUsedTilesCount()}종");
                sb.AppendLine($"        월드 범위  X [{o.x + b.min.x:F1} … {o.x + b.max.x:F1}]  " +
                              $"Y [{o.y + b.min.y:F1} … {o.y + b.max.y:F1}]");
            }
        }

        var lights = Object.FindObjectsByType<Light2D>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        sb.AppendLine($"\n[Light2D] {lights.Length}개");
        foreach (var l in lights)
        {
            sb.AppendLine($"    {Path(l.transform)}  type {l.lightType}  " +
                          $"intensity {l.intensity}  color {l.color}  enabled {l.enabled}");
            sb.AppendLine($"        비추는 Sorting Layer : {TargetLayers(l)}");
        }
        if (lights.Length == 0)
            sb.AppendLine("    없음 — 머티리얼이 Sprite-Lit 계열이면 모든 스프라이트가 검게 나온다 ⚠");

        sb.AppendLine("\n[판정]");
        sb.AppendLine(Verdict(player, maps, cam));

        Debug.Log(sb.ToString());
    }

    [MenuItem("CG2 Lab/진단 — 2D 전역 조명 추가 · 복구", priority = 201)]
    public static void AddGlobalLight2D() // 전역 조명 생성 및 복구
    {
        Light2D light = null;
        foreach (var l in Object.FindObjectsByType<Light2D>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (l.lightType == Light2D.LightType.Global) { light = l; break; }

        bool created = false;
        if (light == null)
        {
            var go = new GameObject("Global Light 2D");
            Undo.RegisterCreatedObjectUndo(go, "2D 전역 조명 추가");
            light = go.AddComponent<Light2D>();
            light.lightType = Light2D.LightType.Global;
            created = true;
        }

        Undo.RecordObject(light, "2D 전역 조명 설정");
        light.intensity = 1f;
        light.color = Color.white;
        light.enabled = true;

        string before = TargetLayers(light);
        AddMissingSortingLayers(light);

        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(
            UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        Selection.activeGameObject = light.gameObject;

        Debug.Log($"[검증] Global Light 2D {(created ? "생성" : "복구")}\n" +
                  $"        비추는 Sorting Layer  이전 : {before}\n" +
                  $"                              이후 : {TargetLayers(light)}\n" +
                  "        URP 2D에서 Lit 스프라이트는 빛이 없으면 검게 그려집니다.\n" +
                  "        어둡게 하려면 이 조명의 intensity나 color를 낮추세요.");
    }

    internal static int RepairAllLight2DTargetLayers() // 모든 2D 조명의 대상 레이어 복구
    {
        int n = 0;
        foreach (var l in Object.FindObjectsByType<Light2D>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (AddMissingSortingLayers(l)) n++;
        return n;
    }

    static bool AddMissingSortingLayers(Light2D light) // 누락된 Sorting Layer 추가
    {
        var so = new SerializedObject(light);
        var prop = so.FindProperty("m_ApplyToSortingLayers");
        if (prop == null || !prop.isArray) return false;

        var have = new System.Collections.Generic.HashSet<int>();
        for (int i = 0; i < prop.arraySize; i++)
            have.Add(prop.GetArrayElementAtIndex(i).intValue);

        var missing = new System.Collections.Generic.List<int>();
        foreach (var l in SortingLayer.layers)
            if (!have.Contains(l.id)) missing.Add(l.id);

        if (missing.Count == 0) return false;

        int at = prop.arraySize;
        prop.arraySize = at + missing.Count;
        for (int i = 0; i < missing.Count; i++)
            prop.GetArrayElementAtIndex(at + i).intValue = missing[i];

        so.ApplyModifiedProperties();
        return true;
    }

    static string Verdict(GameObject player, TilemapRenderer[] maps, Camera cam) // 렌더링 이상 원인 판정
    {
        if (cam != null)
        {
            float depth = Mathf.Abs(cam.transform.position.z);
            if (cam.farClipPlane <= cam.nearClipPlane || cam.farClipPlane < depth)
                return $"    카메라 클립 평면이 무너졌다 — near {cam.nearClipPlane} / far {cam.farClipPlane}.\n" +
                       $"        스프라이트까지 깊이 {depth:F1}이 이 구간에 없어 월드가 통째로 안 그려진다.\n" +
                       "        Cinemachine을 쓴다면 가상 카메라 Lens의 Near/Far Clip Plane을 확인하라.\n" +
                       "        → 'CG2 Lab → 시네머신 → 카메라 리그 구성'을 다시 실행하면 복구된다.";
        }

        {
            var sr0 = player != null ? player.GetComponent<SpriteRenderer>() : null;
            string sh = sr0 != null && sr0.sharedMaterial != null && sr0.sharedMaterial.shader != null
                ? sr0.sharedMaterial.shader.name : "";
            bool lit = sh.Contains("Lit") && !sh.Contains("Unlit");

            if (lit)
            {
                var lights = Object.FindObjectsByType<Light2D>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                if (lights.Length == 0)
                    return $"    스프라이트가 Lit 머티리얼('{sh}')인데 씬에 Light2D가 하나도 없다.\n" +
                           "        URP 2D에서 이 조합은 모든 스프라이트를 검게 그린다.\n" +
                           "        → 'CG2 Lab → 진단 — 2D 전역 조명 추가 · 복구' 실행.";

                string playerLayer = sr0.sortingLayerName;
                bool covered = false;
                foreach (var l in lights)
                    if (l.enabled && l.intensity > 0f && TargetLayers(l).Contains(playerLayer)) covered = true;

                if (!covered)
                    return $"    Light2D는 있지만 '{playerLayer}' 레이어를 비추지 않는다.\n" +
                           "        Sorting Layer를 나중에 추가하면 기존 조명의 대상 목록에 자동으로 들어가지 않는다.\n" +
                           "        → 'CG2 Lab → 진단 — 2D 전역 조명 추가 · 복구' 실행.";
            }
        }

        if (player == null) return "    플레이어가 씬에 없다. 'CG2 Starter → Step 3'로 씬을 다시 빌드하라.";

        var sr = player.GetComponent<SpriteRenderer>();
        if (sr == null) return "    플레이어에 SpriteRenderer가 없다.";
        if (!player.activeInHierarchy) return "    플레이어 GameObject가 비활성이다.";
        if (!sr.enabled) return "    플레이어 SpriteRenderer가 꺼져 있다.";
        if (sr.sprite == null) return "    플레이어에 스프라이트가 할당되지 않았다.";
        if (sr.color.a < 0.05f) return "    플레이어 색의 알파가 0에 가깝다.";

        if (cam != null && !InView(cam, sr.bounds))
            return "    플레이어가 카메라 시야 밖이다. 카메라 위치와 Confiner 경계를 확인하라.";

        if (cam != null && (cam.cullingMask & (1 << player.layer)) == 0)
            return $"    카메라 Culling Mask가 '{LayerMask.LayerToName(player.layer)}' 레이어를 제외하고 있다.";

        int playerIdx = IndexOf(sr.sortingLayerName);
        foreach (var r in maps)
        {
            if (!r.enabled) continue;
            int mapIdx = IndexOf(r.sortingLayerName);
            if (mapIdx > playerIdx || (mapIdx == playerIdx && r.sortingOrder > sr.sortingOrder))
                return $"    '{Path(r.transform)}' 타일맵이 플레이어보다 위에 그려진다.\n" +
                       $"        타일맵 '{r.sortingLayerName}'(index {mapIdx}, order {r.sortingOrder}) > " +
                       $"플레이어 '{sr.sortingLayerName}'(index {playerIdx}, order {sr.sortingOrder})\n" +
                       "        → 'CG2 Lab → 4주차 준비 → 2. Sorting Layer 등록'을 실행해 순서를 바로잡아라.";
        }

        return "    렌더링 조건상 플레이어는 보여야 한다. 위 수치를 함께 확인하라.";
    }

    static string MatInfo(Material m) // 머티리얼 및 셰이더 정보 반환
    {
        if (m == null) return "없음 ⚠";
        string shader = m.shader != null ? m.shader.name : "셰이더 없음 ⚠";
        bool lit = shader.Contains("Lit") && !shader.Contains("Unlit");
        return $"'{m.name}'  셰이더 '{shader}'{(lit ? "  ← Lit 계열: Light2D 필요" : "")}";
    }

    internal static string TargetLayers(Light2D light) // 조명이 적용되는 Sorting Layer 목록 반환
    {
        var prop = new SerializedObject(light).FindProperty("m_ApplyToSortingLayers");
        if (prop == null || !prop.isArray) return "읽을 수 없음";
        if (prop.arraySize == 0) return "없음 ⚠ — 이 조명은 아무것도 비추지 않는다";

        var names = new System.Collections.Generic.List<string>();
        for (int i = 0; i < prop.arraySize; i++)
        {
            int id = prop.GetArrayElementAtIndex(i).intValue;
            names.Add(SortingLayer.IDToName(id) is { Length: > 0 } n ? n : $"id{id}");
        }
        return string.Join(", ", names);
    }

    static int IndexOf(string layerName) // Sorting Layer 인덱스 조회
    {
        var layers = SortingLayer.layers;
        for (int i = 0; i < layers.Length; i++) if (layers[i].name == layerName) return i;
        return -1;
    }

    static bool InView(Camera cam, Bounds b) // 카메라 시야 내 포함 여부 판별
    {
        float halfH = cam.orthographicSize, halfW = halfH * cam.aspect;
        var c = cam.transform.position;
        return b.max.x >= c.x - halfW && b.min.x <= c.x + halfW &&
               b.max.y >= c.y - halfH && b.min.y <= c.y + halfH;
    }

    static string MaskNames(int mask) // Culling Mask 비트마스크를 레이어 이름으로 변환
    {
        if (mask == ~0) return "Everything";
        var sb = new StringBuilder();
        for (int i = 0; i < 32; i++)
        {
            if ((mask & (1 << i)) == 0) continue;
            var n = LayerMask.LayerToName(i);
            if (!string.IsNullOrEmpty(n)) { if (sb.Length > 0) sb.Append(", "); sb.Append(n); }
        }
        return sb.ToString();
    }

    static string Path(Transform t) // 하이어라키 전체 경로 문자열 생성
    {
        var s = t.name;
        while (t.parent != null) { t = t.parent; s = t.name + "/" + s; }
        return s;
    }
}
#endif