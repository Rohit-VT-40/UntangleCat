using System;
using System.Collections.Generic;

namespace UntangleCat.Data
{
    /// <summary>
    /// Complete definition for a single puzzle stage.
    /// </summary>
    [Serializable]
    public class LevelData
    {
        public int stageNumber;
        public string stageName;
        public int maxLives = 3;
        public int gridCols;
        public int gridRows;
        public int gridRx;
        public int gridRy;
        public float blockRadius;
        public float nodeScale;
        public bool freePlacement;
        public bool layerBlocking;
        public bool upperLayerOnlyBlocking;
        public float boardWidth;
        public float boardHeight;
        public List<YarnStrandData> strands = new List<YarnStrandData>();

        public LevelData(int stageNumber, string stageName, int maxLives = 3)
        {
            this.stageNumber = stageNumber;
            this.stageName = stageName;
            this.maxLives = maxLives;
        }
    }
}
