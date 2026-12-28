using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using DynamicMaps.Data;
using DynamicMaps.UI.Components;
using DynamicMaps.Utils;
using EFT;
using EFT.InputSystem;
using EFT.UI;
using JsonType;
using Liquidwarp.Infil.Compat;
using Liquidwarp.Infil.Map;
using Liquidwarp.Infil.Spawn;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Liquidwarp.Infil.UI;

public class SpawnPickerWindow(IntPtr pointer) : MonoBehaviour(pointer)
{
    private static string GroupNote => FikaClientSpawnPatch.Enabled
        ?"\n\n<color=#B3B3B3><i>With Fika, your choice here overrides spawning together. Without one, in a group set to spawn together, you spawn at the host's location.</i></color>"
        : "";

    private static readonly Vector2 MapSize = new(1320f, 940f);
    private static readonly Vector2 PanelSize = new(460f, 940f);
    private static readonly Vector2 MarkerSize = new(64f, 64f);
    private static readonly Vector2 SelectedMarkerSize = new(80f, 80f);
    private static readonly Vector2 PulseSize = new(128f, 128f);
    private const float PulsePeriod = 1.4f;
    private const float DotRadius = MarkerPixels.DotEdgeRadius / MarkerPixels.DotSize;
    private const float MapDim = 0.5f;
    private const float OtherLevelAlpha = 0.4f;

    private static readonly Color MarkerColor = new(0.30f, 0.75f, 1.00f);

    private static SpawnPickerWindow _instance;
    private static ModalInput _pickerInput;
    private static ModalInput _coverInput;
    internal static GameObject CurrentCover { get; private set; }
    private static Sprite _dotSprite;
    private static Sprite _ringSprite;

    private SpawnMarker[] _markers;
    private Image _pulse;
    private float _pulseStart;
    private LocationSettings.Location _location;
    private ESideType _side;
    private DefaultUIButton _ownerButton;
    private Action _onNext;
    private TextMeshProUGUI _infoText;
    private int _selected = -1;

    private readonly record struct SpawnMarker(SpawnSpot Spot, Transform Marker, Image Image, string Levels);

    internal static bool IsOpen => _instance != null || CurrentCover != null;

    public static void Open(MapDef mapDef, LocationSettings.Location location, List<SpawnSpot> spots, ESideType side, InputNode screen, DefaultUIButton ownerButton, Action onNext)
    {
        CloseOpen();

        var root = CreateCanvas("InfilPicker");
        SpawnPickerWindow picker = null;
        try
        {
            picker = root.AddComponent<SpawnPickerWindow>();
            picker._location = location;
            picker._side = side;
            picker._ownerButton = ownerButton;
            picker._onNext = onNext;

            picker.Attach(screen);
            picker.Build(mapDef, spots);
        }
        catch
        {
            if (picker != null) picker.Close();
            else Destroy(root);
            throw;
        }
    }

    // Child nodes see Escape before the location screen does.
    internal void Attach(InputNode screen)
    {
        _instance = this;
        ModalInput.Attach(ref _pickerInput, screen, this);
    }

    public static void CloseOpen()
    {
        if (_instance != null)
            _instance.Close();
    }

    public static void OpenCover(InputNode screen, DefaultUIButton ownerButton)
    {
        CloseCover();
        CurrentCover = CreateCanvas("InfilCover");
        var cover = CurrentCover.AddComponent<Cover>();
        ModalInput.Attach(ref _coverInput, screen, cover);

        var text = CreateText(CreateBackground(CurrentCover), "Loading", HeaderFont(ownerButton), 24f, FontStyles.Normal);
        text.text = "LOADING SPAWN POINTS...";
        text.rectTransform.sizeDelta = new Vector2(800f, 100f);
    }

    public static void CloseCover()
    {
        if (CurrentCover != null)
            Destroy(CurrentCover);
        CurrentCover = null;
    }

    internal static void Unload()
    {
        CloseOpen();
        CloseCover();
        ModalInput.Release(ref _pickerInput);
        ModalInput.Release(ref _coverInput);
        ReleaseSprite(ref _dotSprite);
        ReleaseSprite(ref _ringSprite);

        static void ReleaseSprite(ref Sprite sprite)
        {
            if (sprite == null) return;
            Destroy(sprite.texture);
            Destroy(sprite);
            sprite = null;
        }
    }

    private sealed class Cover(IntPtr pointer) : MonoBehaviour(pointer)
    {
        private void OnDestroy()
        {
            if (CurrentCover == gameObject)
                CurrentCover = null;
            if (_coverInput != null) _coverInput.Detach(this);
        }
    }

    // Interop retains injected InputNode subclasses even after Unity destroys them.
    // Only the two input nodes persist. Each canvas still owns its UI and request identity.
    private sealed class ModalInput(IntPtr pointer) : InputNode(pointer)
    {
        private InputNode _screen;
        private MonoBehaviour _owner;

        internal static void Attach(ref ModalInput node, InputNode screen, MonoBehaviour owner)
        {
            if (node == null)
            {
                var root = new GameObject("InfilInput");
                DontDestroyOnLoad(root);
                node = root.AddComponent<ModalInput>();
            }
            else if (node._screen != null && node._screen != screen)
                node._screen.Remove(node);

            node._owner = owner;
            node.gameObject.SetActive(true);
            if (node._screen != screen)
            {
                node._screen = screen;
                screen.Add(node);
            }
        }

        internal void Detach(MonoBehaviour owner)
        {
            // The previous canvas can be destroyed after its replacement opened.
            if (_owner != owner) return;
            _owner = null;
            var screen = _screen;
            _screen = null;
            gameObject.SetActive(false);
            if (screen != null) screen.Remove(this);
        }

        internal static void Release(ref ModalInput node)
        {
            if (node != null)
            {
                node.Detach(node._owner);
                Destroy(node.gameObject);
            }
            node = null;
        }

        public override ETranslateResult TranslateCommand(ECommand command)
        {
            if (_owner is not SpawnPickerWindow picker) return ETranslateResult.BlockAll;
            if (!command.IsCommand(ECommand.Escape)) return GetDefaultBlockResult(command);
            picker.Close();
            return ETranslateResult.BlockAll;
        }

        public override void TranslateAxes(ref Il2CppStructArray<float> axes) { }

        public override ECursorResult ShouldLockCursor() => ECursorResult.ShowCursor;
    }

    private static TMP_FontAsset HeaderFont(DefaultUIButton button) =>
        button._headerLabel != null ? button._headerLabel.font : null;

    private static GameObject CreateCanvas(string name)
    {
        var root = new GameObject(name, Il2CppType.Of<RectTransform>());
        var canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1000;
        var scaler = root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        root.AddComponent<GraphicRaycaster>();
        return root;
    }

    private static GameObject CreateBackground(GameObject parent)
    {
        var background = UIUtils.CreateUIGameObject(parent, "Background");
        var backgroundRect = background.GetRectTransform();
        backgroundRect.anchorMin = Vector2.zero;
        backgroundRect.anchorMax = Vector2.one;
        backgroundRect.offsetMin = backgroundRect.offsetMax = Vector2.zero;
        background.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.9f);
        return background;
    }

    private void Build(MapDef mapDef, List<SpawnSpot> spots)
    {
        var background = CreateBackground(gameObject);

        BuildMap(background, mapDef, spots);
        BuildPanel(background);

        var chosen = SpawnChoiceStore.Get(_location.Id, _side);
        if (chosen != null)
        {
            for (var i = 0; i < _markers.Length; i++)
                if (_markers[i].Spot.PointIds.SetEquals(chosen.PointIds))
                {
                    Select(i);
                    return;
                }
        }
        Select(-1);
    }

    private void BuildMap(GameObject parent, MapDef mapDef, List<SpawnSpot> spots)
    {
        var mapArea = UIUtils.CreateUIGameObject(parent, "MapArea");
        var mapAreaRect = mapArea.GetRectTransform();
        mapAreaRect.sizeDelta = MapSize;
        mapAreaRect.anchoredPosition = new Vector2(-(PanelSize.x + 20f) / 2f, 0f);

        mapArea.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.5f);
        mapArea.AddComponent<Mask>();
        mapArea.AddComponent<ClickTrigger>().Init(eventData =>
        {
            if (_markers != null && eventData.button == PointerEventData.InputButton.Left)
                Select(-1);
        });

        var map = CreateMapOverview(mapArea, mapDef);
        var zoom = FitMap(map.GetRectTransform(), mapAreaRect, mapDef);

        foreach (var label in map.GetComponentsInChildren<MapLabel>(true))
            label.GetRectTransform().localScale = Vector3.one / zoom;

        // Convert the IL2CPP array once so each spawn marker reuses the same managed array.
        MapLayer[] layers = map.GetComponentsInChildren<MapLayer>(true);
        ShowAllLevels(layers);

        // Dims the map and its labels, under our markers; the mask clips it to the map area
        var dim = UIUtils.CreateUIGameObject(map, "Dim");
        dim.GetRectTransform().sizeDelta = new Vector2(100000f, 100000f);
        var dimImage = dim.AddComponent<Image>();
        dimImage.color = new Color(0f, 0f, 0f, MapDim);
        dimImage.raycastTarget = false;

        // Our markers sit above the map and dim overlay, independent of DynamicMaps' marker hierarchy.
        var markerContainer = UIUtils.CreateUIGameObject(map, "InfilMarkers");
        _pulse = UIUtils.CreateUIGameObject(markerContainer, "Pulse").AddComponent<Image>();
        _pulse.sprite = GetRingSprite();
        _pulse.raycastTarget = false;
        _pulse.rectTransform.sizeDelta = PulseSize;
        _pulse.color = MarkerColor;
        // Its own canvas, so animating it doesn't rebuild the whole picker every frame
        _pulse.gameObject.AddComponent<Canvas>();
        _pulse.gameObject.SetActive(false);

        _markers = new SpawnMarker[spots.Count];
        for (var i = 0; i < spots.Count; i++)
        {
            var spot = spots[i];
            spot.Where = MapDefCatalog.DescribeWhere(mapDef, MapDefCatalog.MapPosition(spot.Position));
            AddSpawnMarker(markerContainer, i, spot, layers, zoom, mapDef.CoordinateRotation);
        }
    }

    private void AddSpawnMarker(GameObject parent, int index, SpawnSpot spot, MapLayer[] layers, float zoom, float rotation)
    {
        var marker = UIUtils.CreateUIGameObject(parent, $"Spawn {spot.Label}");
        var rect = marker.GetRectTransform();
        rect.anchoredPosition = MapDefCatalog.MapPosition(spot.Position);
        rect.sizeDelta = MarkerSize;
        rect.localScale = Vector3.one / zoom;
        rect.localRotation = Quaternion.Euler(0f, 0f, -rotation);

        // A fixed click target around the dot; the visible image grows when selected.
        marker.AddComponent<Image>().color = Color.clear;
        var image = UIUtils.CreateUIGameObject(marker, "Dot").AddComponent<Image>();
        image.sprite = GetDotSprite();
        image.color = MarkerColor;
        image.raycastTarget = false;
        image.rectTransform.sizeDelta = MarkerSize;

        var label = CreateText(marker, "Label", HeaderFont(_ownerButton), 13f, FontStyles.Bold);
        label.text = spot.Label.TrimStart('#');
        label.color = MarkerColor;
        label.alignment = TextAlignmentOptions.Top;
        label.rectTransform.anchorMin = label.rectTransform.anchorMax = new Vector2(0.5f, 0f);
        label.rectTransform.pivot = new Vector2(0.5f, 1f);
        label.rectTransform.sizeDelta = MarkerSize * new Vector2(2.5f, 2f);
        label.rectTransform.anchoredPosition = new Vector2(0f, MarkerSize.y / 2f - SelectedMarkerSize.y * DotRadius);
        UIUtils.TrySetTMPOutline(label);

        _markers[index] = new SpawnMarker(spot, rect, image, MapDefCatalog.DescribeLevels(layers, spot.PointPositions));
        // A late native click retains only the index and the cleared input node.
        marker.AddComponent<ClickTrigger>().Init(eventData =>
        {
            if (_markers != null && eventData.button == PointerEventData.InputButton.Left)
                Select(index);
        });
    }

    private static GameObject CreateMapOverview(GameObject parent, MapDef mapDef)
    {
        var map = UIUtils.CreateUIGameObject(parent, "InfilMap");
        map.AddComponent<Canvas>();
        map.AddComponent<GraphicRaycaster>();
        var rect = map.GetRectTransform();
        rect.sizeDelta = MathUtils.GetRotatedRectangle(mapDef.Bounds.Max - mapDef.Bounds.Min, mapDef.CoordinateRotation);
        rect.localRotation = Quaternion.Euler(0f, 0f, mapDef.CoordinateRotation);

        var layerContainer = UIUtils.CreateUIGameObject(map, "Layers");
        foreach (var pair in mapDef.Layers)
        {
            var layer = MapLayer.Create(layerContainer, pair.Key, pair.Value, -mapDef.CoordinateRotation);
            layer.IsOnDefaultLevel = layer.Level == mapDef.DefaultLevel;
        }

        var labelContainer = UIUtils.CreateUIGameObject(map, "Labels");
        foreach (var labelDef in mapDef.Labels ?? [])
        {
            var label = MapLabel.Create(labelContainer, labelDef, -mapDef.CoordinateRotation, 1f);
            label.HandleNewLayerStatus(LayerStatus.OnTop);
        }

        return map;
    }

    private static float FitMap(RectTransform rect, RectTransform mapArea, MapDef mapDef)
    {
        var zoom = Mathf.Min(mapArea.rect.width / rect.sizeDelta.x, mapArea.rect.height / rect.sizeDelta.y) / 1.1f;
        rect.localScale = Vector3.one * zoom;

        var center = MathUtils.GetMidpoint(mapDef.Bounds.Min, mapDef.Bounds.Max);
        rect.anchoredPosition = -MathUtils.GetRotatedVector2(center, mapDef.CoordinateRotation) * zoom;

        return zoom;
    }

    private void BuildPanel(GameObject parent)
    {
        var font = HeaderFont(_ownerButton);

        var panel = UIUtils.CreateUIGameObject(parent, "Panel");
        var panelRect = panel.GetRectTransform();
        panelRect.sizeDelta = PanelSize;
        panelRect.anchoredPosition = new Vector2((MapSize.x + 20f) / 2f, 0f);
        panel.AddComponent<Image>().color = new Color(0.08f, 0.08f, 0.08f, 0.95f);

        var title = CreateText(panel, "Title", font, 30f, FontStyles.Bold);
        title.text = $"CHOOSE YOUR SPAWN\n<size=60%>{_location.LocalizedName} - {(_side == ESideType.Savage ? "Scav" : "PMC")}</size>";
        SetTop(title.rectTransform, 20f, 90f);

        var help = CreateText(panel, "Help", font, 16f, FontStyles.Italic);
        help.text = "Select a blue dot to pick where you spawn.";
        help.color = new Color(0.7f, 0.7f, 0.7f);
        SetTop(help.rectTransform, 115f, 30f);

        _infoText = CreateText(panel, "Info", font, 20f, FontStyles.Normal);
        _infoText.alignment = TextAlignmentOptions.TopLeft;
        var infoRect = _infoText.rectTransform;
        infoRect.anchorMin = new Vector2(0f, 0f);
        infoRect.anchorMax = new Vector2(1f, 1f);
        infoRect.offsetMin = new Vector2(25f, 170f);
        infoRect.offsetMax = new Vector2(-25f, -160f);

        AddButton(panel, "CONFIRM", 90f, Next);
        AddButton(panel, "BACK", 30f, Close);
    }

    private void AddButton(GameObject parent, string text, float bottom, Action onClick)
    {
        var buttonObject = Instantiate(_ownerButton.gameObject, parent.transform, false);
        buttonObject.name = text;
        buttonObject.SetActive(true);

        var rect = buttonObject.GetRectTransform();
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0f);
        rect.anchoredPosition = new Vector2(0f, bottom);

        var button = buttonObject.GetComponent<DefaultUIButton>();
        button.Interactable = true;
        button.SetRawText(text, 22);
        button.OnClick.RemoveAllListeners();
        button.OnClick.AddListener(onClick);
    }

    private void Select(int index)
    {
        if (_selected >= 0)
            _markers[_selected].Image.rectTransform.sizeDelta = MarkerSize;

        _selected = index;
        _pulse.gameObject.SetActive(index >= 0);
        if (index < 0)
        {
            _infoText.text = "<b>Default: Random spawn</b>\n\nYou spawn at a random spawn point, as usual." + GroupNote;
            return;
        }

        ref readonly var selected = ref _markers[index];
        selected.Image.rectTransform.sizeDelta = SelectedMarkerSize;
        selected.Marker.SetAsLastSibling();
        _pulse.transform.SetParent(selected.Marker, false);
        _pulse.transform.SetAsFirstSibling();
        _pulse.rectTransform.anchoredPosition = Vector2.zero;
        _pulseStart = Time.unscaledTime;
        UpdatePulse();

        var where = selected.Spot.Where;
        var heading = where == null
            ? $"<b>Selected: {selected.Spot.Label}</b>"
            : $"<b>Selected: {selected.Spot.Label}</b>\n{char.ToUpper(where[0])}{where.AsSpan(1)}";
        _infoText.text = selected.Levels != null
            ? $"{heading}\n\nPossible spawn points:\n<indent=20>{selected.Levels}</indent>{GroupNote}"
            : $"{heading}\n\nPossible spawn points: {selected.Spot.PointIds.Count}{GroupNote}";
    }

    private static void ShowAllLevels(MapLayer[] layers)
    {
        // The default level is opaque, so it goes at the bottom with the other levels see-through above it.
        var order = new (int NotDefault, int Level, int Index)[layers.Length];
        for (var i = 0; i < layers.Length; i++)
            order[i] = (layers[i].IsOnDefaultLevel ? 0 : 1, layers[i].Level, i);
        Array.Sort(order);
        foreach (var (_, _, index) in order)
        {
            var layer = layers[index];
            layer.gameObject.SetActive(true);
            layer.transform.SetAsLastSibling();
            // DynamicMaps 1.4 creates SVG child images in LateUpdate. The group
            // covers those images and the raster layers created immediately.
            if (!layer.IsOnDefaultLevel)
                layer.gameObject.AddComponent<CanvasGroup>().alpha = OtherLevelAlpha;
        }
    }

    private static Sprite GetDotSprite()
    {
        if (_dotSprite == null)
            _dotSprite = CreateRoundSprite(ring: false);

        return _dotSprite;
    }

    private static Sprite GetRingSprite()
    {
        if (_ringSprite == null)
            _ringSprite = CreateRoundSprite(ring: true);

        return _ringSprite;
    }

    private static Sprite CreateRoundSprite(bool ring)
    {
        var size = ring ? MarkerPixels.RingSize : MarkerPixels.DotSize;
        var pixels = new Il2CppStructArray<Color>(size * size);
        MarkerPixels.Fill(pixels.AsSpan(), ring);
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Trilinear,
            hideFlags = HideFlags.DontUnloadUnusedAsset,
        };

        try
        {
            texture.SetPixels(pixels);
            texture.Apply(true, true);
            var sprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f));
            sprite.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return sprite;
        }
        catch
        {
            Destroy(texture);
            throw;
        }
    }

    private void Next()
    {
        var advance = _onNext;
        if (advance == null)
            return;

        _onNext = null;
        SpawnChoiceStore.Set(_location.Id, _side, _selected < 0 ? null : _markers[_selected].Spot);
        Close();
        advance();
    }

    private void Close()
    {
        if (this == null) return;
        ReleaseContents();
        gameObject.SetActive(false);
        Destroy(gameObject);
    }

    // Drop picker data now, but detach from the screen after input dispatch ends.
    private void ReleaseContents()
    {
        _onNext = null;
        _location = null;
        _ownerButton = null;
        _pulse = null;
        _infoText = null;
        _markers = null;
        _selected = -1;
    }

    private void Update()
    {
        if (_ownerButton == null || !_ownerButton.isActiveAndEnabled)
        {
            Close();
            return;
        }

        if (Input.GetMouseButtonDown(1))
            Select(-1);

        if (_selected >= 0)
            UpdatePulse();
    }

    private void UpdatePulse()
    {
        var t = (Time.unscaledTime - _pulseStart) % PulsePeriod / PulsePeriod;
        _pulse.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.25f, 1f, 1f - (1f - t) * (1f - t));
        _pulse.canvasRenderer.SetAlpha(0.9f * (1f - t));
    }

    private void OnDestroy()
    {
        if (_instance == this)
            _instance = null;

        ReleaseContents();
        if (_pickerInput != null) _pickerInput.Detach(this);
    }

    private static void SetTop(RectTransform rect, float top, float height)
    {
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.offsetMin = new Vector2(25f, -top - height);
        rect.offsetMax = new Vector2(-25f, -top);
    }

    internal static TextMeshProUGUI CreateText(GameObject parent, string name, TMP_FontAsset font, float size, FontStyles style)
    {
        var text = UIUtils.CreateUIGameObject(parent, name).AddComponent<TextMeshProUGUI>();
        if (font != null)
            text.font = font;
        text.fontSize = size;
        text.fontStyle = style;
        text.color = Color.white;
        text.alignment = TextAlignmentOptions.Center;
        text.enableWordWrapping = true;
        text.raycastTarget = false;
        return text;
    }
}
