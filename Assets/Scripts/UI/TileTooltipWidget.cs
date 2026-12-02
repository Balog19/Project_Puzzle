using System;
using System.Text;
using Puzzle.Buildings;
using Puzzle.Core;
using Puzzle.Economy;
using Puzzle.Player;
using Puzzle.Terrain;
using UnityEngine;
using UnityEngine.UIElements;

namespace Puzzle.UI
{
    /// <summary>When the tile tooltip shows.</summary>
    public enum TooltipMode
    {
        AlwaysOn,
        HoldKey
    }

    // this class is basically just one giant tooltip that follows the mouse cursor and shows different helpful information
    // (layout: UI/Layouts/TileTooltip.uxml, was the uGUI TileHoverInfo)
    // info shown:
    // while placing -> cost, why it cant go there or how efficient it would be on this land
    // not while placing -> what the hovered tile would be good for
    // keys come from GameControls: TooltipHold (Left Shift) and TooltipToggleMode (G); settings live on GameHUD
    public class TileTooltipWidget : Widget
    {
        private const string ModePrefKey = "TileHoverInfo.Mode";

        public event Action<TooltipMode> ModeChanged;
        public TooltipMode Mode { get; private set; }

        private readonly Game _game;
        private readonly PlayerController _player;
        private readonly Label _text;
        private readonly Vector2 _offset;
        private readonly bool _alwaysShowWhilePlacing;
        private readonly bool _rememberMode;
        private readonly StringBuilder _sb = new StringBuilder();

        /// <param name="offset">Distance from the cursor in panel pixels (x right, y down).</param>
        public TileTooltipWidget(VisualElement root, Game game, PlayerController player, TooltipMode mode,
            Vector2 offset, bool alwaysShowWhilePlacing, bool rememberMode) : base(root)
        {
            _game = game;
            _player = player;
            _offset = offset;
            _alwaysShowWhilePlacing = alwaysShowWhilePlacing;
            _rememberMode = rememberMode;
            _text = Q<Label>("text");
            Root.pickingMode = PickingMode.Ignore; // never blocks clicks, never counts as "over UI"

            Mode = rememberMode && PlayerPrefs.HasKey(ModePrefKey) ? (TooltipMode)PlayerPrefs.GetInt(ModePrefKey) : mode;

            player.TooltipModeTogglePressed += ToggleMode;
            OnDispose(() => player.TooltipModeTogglePressed -= ToggleMode);

            Hide();
        }

        public void SetMode(TooltipMode newMode)
        {
            Mode = newMode;
            if (_rememberMode) PlayerPrefs.SetInt(ModePrefKey, (int)Mode);
            ModeChanged?.Invoke(Mode);
        }

        public void ToggleMode() =>
            SetMode(Mode == TooltipMode.AlwaysOn ? TooltipMode.HoldKey : TooltipMode.AlwaysOn);

        // ticked = always on
        public void SetAlwaysOn(bool alwaysOn) =>
            SetMode(alwaysOn ? TooltipMode.AlwaysOn : TooltipMode.HoldKey);

        /// <summary>Called every frame by GameHUD.</summary>
        public void LateUpdate()
        {
            PointerInfo pointer = _player.Pointer;
            if (!ShouldShow() || pointer.IsOverUI || !pointer.Cell.HasValue || Root.panel == null)
            {
                Hide();
                return;
            }

            _sb.Clear();
            IPlacementMode placement = _player.Placement;
            if (_player.IsDemolishing) DescribeDemolish(_player.DemolishTarget);
            else if (placement != null) DescribePlacement(placement, pointer.Cell.Value);
            else DescribeTile(pointer.Cell.Value);

            if (_sb.Length == 0)
            {
                Hide();
                return;
            }

            _text.text = _sb.ToString();
            Vector2 flipped = new Vector2(pointer.ScreenPosition.x, Screen.height - pointer.ScreenPosition.y);
            Vector2 position = RuntimePanelUtils.ScreenToPanel(Root.panel, flipped) + _offset;
            Root.style.left = position.x;
            Root.style.top = position.y;
            Show();
        }

        private bool ShouldShow()
        {
            if (Mode == TooltipMode.AlwaysOn) return true;
            if (_player.IsDemolishing) return true; // always say what would be destroyed
            if (_alwaysShowWhilePlacing && _player.Placement != null) return true;
            return _player.IsTooltipHeld;
        }

        private void DescribePlacement(IPlacementMode placement, Vector2Int cell)
        {
            BuildingData b = placement.Building;
            if (b == null) return;

            _sb.Append("<b>").Append(b.DisplayName).Append("</b>");
            string cost = UIFormat.Amounts(b.Cost);
            if (cost.Length > 0) _sb.Append("\nCost: ").Append(cost);

            if (!string.IsNullOrEmpty(placement.InvalidReason))
                _sb.Append("\n<color=#FF6B5B>").Append(placement.InvalidReason).Append("</color>");
            else if ((b.Produces && !b.IsFarmhouse) || b.Harvests)
                _sb.Append("\nSpeed here: ").Append((placement.PreviewEfficiency * 100f).ToString("0")).Append('%');

            if (b.Harvests) DescribeHarvestRange(b, BuildingSystem.FootprintAt(b, cell));
            if (b.IsFarmhouse)
                _sb.Append("\nPlace ").Append(b.FieldBuilding.DisplayName).Append(" touching it (up to ").Append(b.MaxFields).Append(')');
            else if (IsField(b)) DescribeField(b, BuildingSystem.FootprintAt(b, cell));
        }

        // a field (Farmland) about to be placed: how fertile the ground is and whether it joins a farm
        private void DescribeField(BuildingData field, RectInt area)
        {
            float sum = 0f;
            int count = 0;
            foreach (Vector2Int c in area.allPositionsWithin)
            {
                sum += _game.Tiles.GetFertility(c);
                count++;
            }
            float fertility = count > 0 ? sum / count : 0f;
            _sb.Append("\nFertility here: ").Append((fertility * 100f).ToString("0")).Append('%');
            if (_game.Farms.WouldConnect(field, area)) _sb.Append("\nJoins a farm");
            else _sb.Append("\n<color=#FF6B5B>Must touch a Farmhouse or its fields</color>");
        }

        private bool IsField(BuildingData data)
        {
            foreach (BuildingData other in _game.Config.Buildings)
            {
                if (other != null && other.FieldBuilding == data) return true;
            }
            return false;
        }

        // "Demolish Lumberjack" + what would be lost with it
        private void DescribeDemolish(Building target)
        {
            if (target == null) return;

            _sb.Append("<color=#FF6B5B><b>Demolish ").Append(target.DisplayName).Append("</b></color>");
            if (target.Inventory == null) return;

            bool first = true;
            foreach (var item in target.Inventory.Contents)
            {
                if (item.Value < 1f) continue;
                _sb.Append(first ? "\nLoses: " : ", ").Append(UIFormat.Whole(item.Value)).Append(' ').Append(item.Key.DisplayName);
                first = false;
            }
        }

        // "Wood in range: 120 in 12 tiles" for a harvester about to be placed here
        private void DescribeHarvestRange(BuildingData b, RectInt footprint)
        {
            TileMap tiles = _game.Tiles;
            int count = 0;
            float total = 0f;
            string label = null;
            foreach (Vector2Int c in _game.Grid.CellsWithin(footprint, b.HarvestRadius))
            {
                if ((tiles.GetTags(c) & b.HarvestTag) == 0) continue;
                count++;
                total += tiles.GetResource(c);
                if (label == null && tiles.GetResourceType(c) != null) label = tiles.GetResourceType(c).DisplayName;
            }

            _sb.Append('\n').Append(label ?? b.HarvestTag.ToString()).Append(" in range: ");
            if (label != null) _sb.Append(UIFormat.Whole(total)).Append(" in ");
            _sb.Append(count).Append(count == 1 ? " tile" : " tiles");
        }

        private void DescribeTile(Vector2Int cell)
        {
            TileMap tiles = _game.Tiles;
            TileType t = tiles.GetTile(cell);

            if (t != null)
            {
                _sb.Append("<b>").Append(t.DisplayName).Append("</b>");
                if (t.Buildable)
                    _sb.Append("\nFertility ").Append((tiles.GetFertility(cell) * 100f).ToString("0")).Append('%');
                if (t.HasResource)
                {
                    float amount = tiles.GetResource(cell);
                    _sb.Append('\n').Append(t.Resource.DisplayName).Append(": ").Append(UIFormat.Whole(amount))
                       .Append(" / ").Append(UIFormat.Whole(t.ResourceAmount));
                    if (amount < t.ResourceAmount - 0.001f && t.RegrowthPerTick > 0f) _sb.Append(" (regrowing)");
                }
                TileTag shown = tiles.GetTags(cell) & ~TileTag.Ground;
                if (shown != TileTag.None)
                    _sb.Append("\n<size=80%>").Append(shown.ToString()).Append("</size>");
            }

            if (_game.Buildings.TryGetAt(cell, out Building building))
            {
                if (_sb.Length > 0) _sb.Append('\n');
                _sb.Append(building.DisplayName);
                if (building.Producer != null || building.Harvester != null)
                    _sb.Append(" · ").Append((building.Efficiency * 100f).ToString("0")).Append("% speed");
            }
        }
    }
}
