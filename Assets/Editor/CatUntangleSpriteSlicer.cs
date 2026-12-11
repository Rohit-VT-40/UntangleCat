using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace UntangleCat.Editor
{
    public static class CatUntangleSpriteSlicer
    {
        private const string SheetPath = "Assets/Sprites/UI/CatUntangle_UI_SpriteSheet.png";

        private struct SpriteSliceDef
        {
            public string name;
            public Rect rect;
            public Vector4 border;
        }

        [MenuItem("Tools/Cat Untangle/Slice UI Sprite Sheet")]
        public static void SliceSpriteSheet()
        {
            var importer = AssetImporter.GetAtPath(SheetPath) as TextureImporter;
            if (importer == null)
            {
                Debug.LogError($"Could not find TextureImporter at {SheetPath}. Make sure the file is imported in Unity.");
                return;
            }

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Multiple;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.filterMode = FilterMode.Bilinear;

            var slices = GetSliceDefinitions();
            var metas = new SpriteMetaData[slices.Count];
            for (int i = 0; i < slices.Count; i++)
            {
                metas[i] = new SpriteMetaData
                {
                    name = slices[i].name,
                    rect = slices[i].rect,
                    alignment = (int)SpriteAlignment.Center,
                    pivot = new Vector2(0.5f, 0.5f),
                    border = slices[i].border
                };
            }

#pragma warning disable CS0618
            importer.spritesheet = metas;
#pragma warning restore CS0618

            EditorUtility.SetDirty(importer);
            importer.SaveAndReimport();
            Debug.Log($"Successfully sliced {slices.Count} sprites in {SheetPath}!");
        }

        private static List<SpriteSliceDef> GetSliceDefinitions()
        {
            return new List<SpriteSliceDef>
            {
                new SpriteSliceDef { name = "pill_purple_bar", rect = new Rect(24, 924, 280, 76), border = new Vector4(38, 12, 38, 12) },
                new SpriteSliceDef { name = "btn_green_play", rect = new Rect(328, 872, 460, 128), border = new Vector4(64, 18, 64, 18) },
                new SpriteSliceDef { name = "btn_yellow_tab", rect = new Rect(812, 932, 220, 68), border = new Vector4(34, 12, 34, 12) },
                new SpriteSliceDef { name = "btn_circle_purple", rect = new Rect(1056, 872, 128, 128), border = Vector4.zero },
                new SpriteSliceDef { name = "nav_purple_bar", rect = new Rect(24, 708, 720, 140), border = Vector4.zero },
                new SpriteSliceDef { name = "btn_plus_green", rect = new Rect(768, 752, 96, 96), border = Vector4.zero },
                new SpriteSliceDef { name = "btn_gear_purple", rect = new Rect(888, 720, 128, 128), border = Vector4.zero },
                new SpriteSliceDef { name = "badge_alert_red", rect = new Rect(1040, 784, 64, 64), border = Vector4.zero },
                new SpriteSliceDef { name = "icon_coin_paw", rect = new Rect(1128, 720, 128, 128), border = Vector4.zero },
                new SpriteSliceDef { name = "icon_heart", rect = new Rect(24, 556, 128, 128), border = Vector4.zero },
                new SpriteSliceDef { name = "icon_play_triangle", rect = new Rect(176, 604, 80, 80), border = Vector4.zero },
                new SpriteSliceDef { name = "icon_paw_green", rect = new Rect(280, 620, 64, 64), border = Vector4.zero },
                new SpriteSliceDef { name = "icon_gift", rect = new Rect(368, 556, 128, 128), border = Vector4.zero },
                new SpriteSliceDef { name = "icon_target", rect = new Rect(520, 556, 128, 128), border = Vector4.zero },
                new SpriteSliceDef { name = "icon_shop", rect = new Rect(672, 556, 128, 128), border = Vector4.zero },
                new SpriteSliceDef { name = "icon_noads", rect = new Rect(824, 556, 128, 128), border = Vector4.zero },
                new SpriteSliceDef { name = "icon_trophy", rect = new Rect(976, 556, 128, 128), border = Vector4.zero },
                new SpriteSliceDef { name = "icon_house", rect = new Rect(1128, 556, 128, 128), border = Vector4.zero },
                new SpriteSliceDef { name = "icon_book", rect = new Rect(24, 404, 128, 128), border = Vector4.zero }
            };
        }
    }
}
