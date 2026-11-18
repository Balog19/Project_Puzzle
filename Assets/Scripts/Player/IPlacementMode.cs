using Puzzle.Buildings;

namespace Puzzle.Player
{
    /// <summary>
    /// An interaction mode that places something (a building, roads). Exposes what the spot under the
    /// mouse would be like, so UI such as the tile tooltip can explain it without knowing the mode.
    /// </summary>
    public interface IPlacementMode : IInteractionMode
    {
        /// <summary>What is being placed.</summary>
        BuildingData Building { get; }

        /// <summary>Why the spot under the mouse can't be used ("Can't build on Water"), or null if it can.</summary>
        string InvalidReason { get; }

        /// <summary>How good the land under the mouse is for it (1 = normal); 0 when there's no valid land.</summary>
        float PreviewEfficiency { get; }
    }
}
