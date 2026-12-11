using UnityEngine;

namespace UntangleCat.Visuals
{
    /// <summary>
    /// Holds pre-baked PNG sprite references for the wooden tabletop, knitted carpet, and corner props.
    /// Loaded from Resources/TabletopSprites at runtime with zero per-frame procedural shader cost.
    /// </summary>
    [CreateAssetMenu(fileName = "TabletopSprites", menuName = "UntangleCat/Tabletop Sprite Set")]
    public class TabletopSpriteSet : ScriptableObject
    {
        public Sprite woodPlanksTile;
        public Sprite woodVignette;
        public Sprite carpetMat;
        public Sprite carpetShadow;
        public Sprite pawWatermark;
        public Sprite leavesTopLeft;
        public Sprite yarnBallPink;
        public Sprite yarnBallCream;
        public Sprite pawCookie;
        public Sprite ginghamClothBottomRight;
    }
}
