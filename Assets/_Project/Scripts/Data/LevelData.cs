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
        public int maxLives = 4;
        public List<YarnStrandData> strands = new List<YarnStrandData>();

        public LevelData(int stageNumber, string stageName, int maxLives = 4)
        {
            this.stageNumber = stageNumber;
            this.stageName = stageName;
            this.maxLives = maxLives;
        }
    }
}
