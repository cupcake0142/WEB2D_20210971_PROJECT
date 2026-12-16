using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.Tilemaps;
using UnityEngine.UI;

[ExecuteAlways]
[DefaultExecutionOrder(100)]
public class CG2Theme : MonoBehaviour
{
    public CG2Palette palette; // 현재 적용할 팔레트 에셋
    [Tooltip("Play 중 T 키로 바꿔 끼울 테마들. 비어 있으면 스왑하지 않는다.")]
    public CG2Palette[] presets; // 순환 스왑할 프리셋 팔레트 배열

    [Header("단계별 적용 — 3단계 UI · 4단계 씬 톤")]
    public bool applyUI = true; // UI 색상 적용 여부
    public bool applySceneTone = true; // 씬 조명 및 타일맵 톤 적용 여부

    [Header("레이어 톤 — 타일에 섞을 정도 (0 = 원본 그대로)")]
    [Range(0, 1)] public float groundTint = 0.7f; // 바닥 타일맵 색상 혼합 비율
    [Range(0, 1)] public float wallTint = 0.45f; // 벽 타일맵 색상 혼합 비율
    [Tooltip("캐릭터 조명(CG2 Entity Light)에 환경광을 섞는 정도. 0 = 흰색(가독성 최우선), 1 = 배경과 같은 톤")]
    [Range(0, 1)] public float characterTint = 0.25f; // 캐릭터 조명 환경광 혼합 비율

    public const string ENTITY_LIGHT = "CG2 Entity Light"; // 캐릭터 전용 2D 조명 오브젝트 이름

    [Tooltip("버튼이 비활성일 때 글자·아이콘 알파 — 색만으로 상태를 전달하지 않는다")]
    [Range(0, 1)] public float disabledContentAlpha = 0.4f; // 비활성 버튼 내부 요소 투명도

    [Tooltip("포커스 링(키보드·패드 선택) — 9-슬라이스 테두리 스프라이트")]
    public Sprite focusRingSprite; // 포커스 테두리 스프라이트
    public float ringOutset = 4f; // 포커스 링 바깥쪽 여백 크기

    readonly List<(Selectable sel, Graphic[] content, Image ring)> _buttons = new(); // 관리 중인 버튼 UI 목록
    CG2Palette _original; // 프리셋 순환 전 초기 팔레트 백업
    int _presetIndex = -1; // 현재 선택된 프리셋 인덱스

    public CG2Palette Current => palette; // 현재 활성 팔레트 반환 프로퍼티

    void OnEnable() // 컴포넌트 활성화 시 이벤트 구독 및 테마 적용
    {
        CG2Palette.Changed += OnPaletteChanged;
        Apply();
    }

    void OnDisable() => CG2Palette.Changed -= OnPaletteChanged; // 컴포넌트 비활성화 시 이벤트 구독 해제

    void OnPaletteChanged(CG2Palette p) // 팔레트 에셋 값 변경 감지 콜백
    {
        if (p == palette) Apply();
    }

    void Update() // 플레이 중 T 키 입력 감지 및 프리셋 전환
    {
        if (!Application.isPlaying || presets == null || presets.Length == 0) return;
        var kb = Keyboard.current;
        if (kb != null && kb.tKey.wasPressedThisFrame) NextPreset();
    }

    public void NextPreset() // 다음 프리셋 팔레트로 순환 교체
    {
        if (_original == null) _original = palette;
        _presetIndex++;
        palette = _presetIndex < presets.Length ? presets[_presetIndex] : _original;
        if (_presetIndex >= presets.Length) _presetIndex = -1;
        Apply();
        Debug.Log($"[테마] {palette.themeName} — 주조 {CG2Palette.Hex(palette.main)} · 강조 {CG2Palette.Hex(palette.accent)}");
    }

    void LateUpdate() // 버튼 상호작용 상태 및 포커스 링 표시 갱신
    {
        var selected = UnityEngine.EventSystems.EventSystem.current != null
            ? UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject : null;
        foreach (var (sel, content, ring) in _buttons)
        {
            if (sel == null) continue;
            bool on = sel.IsInteractable();
            float a = on ? 1f : disabledContentAlpha;
            foreach (var g in content)
            {
                if (g == null) continue;
                var c = g.color;
                if (!Mathf.Approximately(c.a, a)) { c.a = a; g.color = c; }
            }
            if (ring != null) ring.enabled = focusRingSprite != null && on && selected == sel.gameObject;
        }
    }

    public void Apply() // 현재 팔레트 색상을 씬과 UI 전체에 일괄 적용
    {
        if (palette == null) return;
        var p = palette;

        if (applySceneTone)
        {
            var cam = Camera.main;
            if (cam != null) cam.backgroundColor = p.main;
            foreach (var l in FindObjectsByType<Light2D>(FindObjectsSortMode.None))
                if (l.lightType == Light2D.LightType.Global)
                    l.color = l.name == ENTITY_LIGHT ? Color.Lerp(Color.white, p.Ambient, characterTint) : p.Ambient;

            Tint("Tilemap_Ground", Color.Lerp(Color.white, CG2Palette.HSV(CG2Palette.Hue(p.main), 0.5f, 1f), groundTint));
            Tint("Tilemap_Wall", Color.Lerp(Color.white, CG2Palette.HSV(CG2Palette.Hue(p.sub1), 0.4f, 1f), wallTint));
        }

        _buttons.Clear();
        if (!applyUI) return;
        foreach (var canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (!canvas.isRootCanvas) continue;
            foreach (var g in canvas.GetComponentsInChildren<Graphic>(true)) PaintGraphic(g, p);
            foreach (var s in canvas.GetComponentsInChildren<Selectable>(true)) PaintSelectable(s, p);
        }
    }

    static void Tint(string name, Color c) // 지정된 이름의 타일맵 정점 색상 변경
    {
        var go = GameObject.Find(name);
        if (go != null && go.TryGetComponent<Tilemap>(out var tm)) tm.color = c;
    }

    static void PaintGraphic(Graphic g, CG2Palette p) // 개별 UI 그래픽 요소에 팔레트 색상 배정
    {
        string n = g.name, parent = g.transform.parent != null ? g.transform.parent.name : "";

        if (g is TMP_Text t)
        {
            t.color = n == "Title" ? p.accent : p.text;
            return;
        }
        if (g is not Image img) return;

        if (n == "TopBar") img.color = WithAlpha(p.main, 0.85f);
        else if (n == "Window") img.color = WithAlpha(p.sub1, 0.97f);
        else if (n.EndsWith("Panel")) img.color = WithAlpha(p.main, 0.7f);
        else if (n == "BG" && (parent == "HpBar" || parent == "ExpBar")) img.color = WithAlpha(CG2Palette.ShiftValue(p.main, -0.05f), 0.9f);
        else if (n == "F" && Ancestor(g.transform, "HpBar")) img.color = p.danger;
        else if (n == "F" && Ancestor(g.transform, "ExpBar")) img.color = p.accent;
    }

    void PaintSelectable(Selectable s, CG2Palette p) // 버튼 및 슬라이더의 상태별 색상 블록 설정
    {
        if (s is Slider)
        {
            s.transition = Selectable.Transition.None;
            return;
        }
        if (s.targetGraphic == null) return;

        s.targetGraphic.color = Color.white;
        s.transition = Selectable.Transition.ColorTint;
        s.colors = new ColorBlock
        {
            normalColor = p.ButtonNormal,
            highlightedColor = p.ButtonHighlighted,
            pressedColor = p.ButtonPressed,
            selectedColor = p.ButtonSelected,
            disabledColor = p.ButtonDisabled,
            colorMultiplier = 1f,
            fadeDuration = 0.08f,
        };

        var ring = FocusRing(s, p);
        var content = new List<Graphic>();
        foreach (var g in s.GetComponentsInChildren<Graphic>(true))
            if (g != s.targetGraphic && g != ring) content.Add(g);
        _buttons.Add((s, content.ToArray(), ring));
    }

    Image FocusRing(Selectable s, CG2Palette p) // 버튼 선택 표시용 포커스 링 UI 생성 및 갱신
    {
        var t = s.transform.Find("FocusRing");
        Image ring;
        if (t == null)
        {
            var go = new GameObject("FocusRing", typeof(RectTransform), typeof(Image)) { layer = s.gameObject.layer };
            go.transform.SetParent(s.transform, false);
            ring = go.GetComponent<Image>();
        }
        else ring = t.GetComponent<Image>();
        var rt = (RectTransform)ring.transform;
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(-ringOutset, -ringOutset); rt.offsetMax = new Vector2(ringOutset, ringOutset);
        ring.sprite = focusRingSprite;
        ring.type = Image.Type.Sliced;
        ring.color = p.FocusRing;
        ring.raycastTarget = false;
        ring.enabled = false;
        return ring;
    }

    static bool Ancestor(Transform t, string name) // 상위 부모 계층에 특정 이름의 오브젝트 존재 여부 확인
    {
        for (var x = t.parent; x != null; x = x.parent) if (x.name == name) return true;
        return false;
    }

    static Color WithAlpha(Color c, float a) { c.a = a; return c; } // 색상의 알파 채널 값만 변경하여 반환
}