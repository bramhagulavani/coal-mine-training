using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using ZXing;
using ZXing.Common;
using ZXing.QrCode;
using ZXing.QrCode.Internal;

namespace CoalMineVR.ArInspection.Editor
{
    /// <summary>
    /// Exports 1024x1024 per-item QR PNG tags (EC Level Q, >=4 module quiet zone) and 300 DPI A4 print sheets
    /// (2x3 layout, ~6 cm tags with cut marks) to &lt;ProjectRoot&gt;/Exports/QR/ outside Assets/.
    /// </summary>
    public static class QrSheetExporter
    {
        private const int TagImageSize = 1024;
        private const int TagQrRenderSize = 820;
        private const int SheetWidth = 2480;   // A4 @ 300 DPI
        private const int SheetHeight = 3508;  // A4 @ 300 DPI
        private const int SheetQrPixels = 708; // ~6.0 cm @ 300 DPI

        private static readonly Color32 White = new Color32(255, 255, 255, 255);
        private static readonly Color32 Black = new Color32(15, 23, 42, 255);
        private static readonly Color32 Muted = new Color32(71, 85, 105, 255);
        private static readonly Color32 CutLine = new Color32(148, 163, 184, 255);

        [MenuItem("CoalMineVR/AR/Export QR Sheet")]
        public static void ExportQrSheetMenu()
        {
            if (!File.Exists(InspectionCatalogValidator.CatalogAssetPath))
            {
                EditorUtility.DisplayDialog("QR Sheet Exporter", "Catalog missing at " + InspectionCatalogValidator.CatalogAssetPath, "OK");
                return;
            }

            string json = File.ReadAllText(InspectionCatalogValidator.CatalogAssetPath, Encoding.UTF8);
            CatalogLoadResult loadResult = InspectionCatalogLoader.LoadFromJson(json, false);
            if (!loadResult.Loaded || loadResult.QrItems.Count == 0)
            {
                EditorUtility.DisplayDialog("QR Sheet Exporter",
                    "Failed to load QR-enabled items: " + loadResult.ErrorMessage, "OK");
                return;
            }

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string outputDir = Path.Combine(projectRoot, "Exports", "QR");
            Directory.CreateDirectory(outputDir);

            InspectionSettings settings = loadResult.Catalog.settings;
            string prefix = !string.IsNullOrEmpty(settings.qrPrefix) ? settings.qrPrefix : "CMVR1";
            string kind = !string.IsNullOrEmpty(settings.qrKind) ? settings.qrKind : "EQ";

            BarcodeWriterGeneric tagWriter = new BarcodeWriterGeneric
            {
                Format = BarcodeFormat.QR_CODE,
                Options = new QrCodeEncodingOptions
                {
                    Width = TagQrRenderSize,
                    Height = TagQrRenderSize,
                    Margin = 4,
                    ErrorCorrection = ErrorCorrectionLevel.Q
                }
            };

            BarcodeWriterGeneric sheetWriter = new BarcodeWriterGeneric
            {
                Format = BarcodeFormat.QR_CODE,
                Options = new QrCodeEncodingOptions
                {
                    Width = SheetQrPixels,
                    Height = SheetQrPixels,
                    Margin = 4,
                    ErrorCorrection = ErrorCorrectionLevel.Q
                }
            };

            List<InspectionItem> items = loadResult.QrItems;
            int individualCount = 0;

            for (int i = 0; i < items.Count; i++)
            {
                InspectionItem item = items[i];
                string payload = prefix + "|" + kind + "|" + item.id;
                BitMatrix matrix = tagWriter.Encode(payload);

                Color32[] pixels = CreateBlankCanvas(TagImageSize, TagImageSize, White);
                int qrX = (TagImageSize - matrix.Width) / 2;
                int qrYFromTop = 44;
                BlitBitMatrix(pixels, TagImageSize, TagImageSize, matrix, qrX, qrYFromTop, Black);

                string titleLine = Truncate(item.title.ToUpperInvariant(), 28);
                string idLine = item.id + "  [" + payload + "]";
                DrawTextCentered(pixels, TagImageSize, TagImageSize, titleLine, TagImageSize / 2, qrYFromTop + matrix.Height + 34, 4, Black);
                DrawTextCentered(pixels, TagImageSize, TagImageSize, idLine, TagImageSize / 2, qrYFromTop + matrix.Height + 82, 3, Muted);

                string filePath = Path.Combine(outputDir, "qr_" + item.id + ".png");
                SavePng(pixels, TagImageSize, TagImageSize, filePath);
                individualCount++;
            }

            // Generate A4 sheets (2 columns x 3 rows = 6 per sheet)
            int totalSheets = Mathf.CeilToInt(items.Count / 6f);
            for (int sheetIdx = 0; sheetIdx < totalSheets; sheetIdx++)
            {
                Color32[] sheetPixels = CreateBlankCanvas(SheetWidth, SheetHeight, White);

                string header = "COALMINEVR PRE-SHIFT QR TAGS - SHEET " + (sheetIdx + 1) + "/" + totalSheets +
                                " (PRINT 100% / 300 DPI / MATTE)";
                DrawTextCentered(sheetPixels, SheetWidth, SheetHeight, header, SheetWidth / 2, 72, 4, Black);

                const int marginX = 180;
                const int colGap = 200;
                const int cellW = 960;
                const int startYTop = 180;
                const int rowGap = 70;
                const int cellH = 1000;

                for (int slot = 0; slot < 6; slot++)
                {
                    int idx = sheetIdx * 6 + slot;
                    if (idx >= items.Count) break;

                    InspectionItem item = items[idx];
                    string payload = prefix + "|" + kind + "|" + item.id;
                    BitMatrix matrix = sheetWriter.Encode(payload);

                    int col = slot % 2;
                    int row = slot / 2;
                    int cellLeft = marginX + col * (cellW + colGap);
                    int cellTop = startYTop + row * (cellH + rowGap);

                    DrawCellCutMarks(sheetPixels, SheetWidth, SheetHeight, cellLeft, cellTop, cellW, cellH, CutLine);

                    int qrX = cellLeft + (cellW - matrix.Width) / 2;
                    int qrY = cellTop + 44;
                    BlitBitMatrix(sheetPixels, SheetWidth, SheetHeight, matrix, qrX, qrY, Black);

                    string titleLine = Truncate(item.title.ToUpperInvariant(), 26);
                    string subLine = item.id + "  |  " + payload;
                    DrawTextCentered(sheetPixels, SheetWidth, SheetHeight, titleLine, cellLeft + cellW / 2, qrY + matrix.Height + 42, 4, Black);
                    DrawTextCentered(sheetPixels, SheetWidth, SheetHeight, subLine, cellLeft + cellW / 2, qrY + matrix.Height + 96, 3, Muted);
                }

                string sheetPath = Path.Combine(outputDir, string.Format("A4_QR_Sheet_{0:00}.png", sheetIdx + 1));
                SavePng(sheetPixels, SheetWidth, SheetHeight, sheetPath);
            }

            string summary = "Exported " + individualCount + " QR tag PNGs (1024x1024) and " +
                             totalSheets + " A4 300-DPI print sheet(s) to:\n" + outputDir;
            Debug.Log("[ArInspection][QrExporter] " + summary);
            EditorUtility.DisplayDialog("QR Sheet Exported", summary, "OK");
        }

        private static Color32[] CreateBlankCanvas(int w, int h, Color32 bg)
        {
            Color32[] pixels = new Color32[w * h];
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = bg;
            return pixels;
        }

        private static void SavePng(Color32[] pixels, int w, int h, string path)
        {
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            try
            {
                tex.SetPixels32(pixels);
                tex.Apply(false, false);
                byte[] png = ImageConversion.EncodeToPNG(tex);
                File.WriteAllBytes(path, png);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(tex);
            }
        }

        private static void SetPixelTopDown(Color32[] pixels, int w, int h, int x, int yFromTop, Color32 col)
        {
            if (x < 0 || x >= w || yFromTop < 0 || yFromTop >= h) return;
            int texY = h - 1 - yFromTop;
            pixels[texY * w + x] = col;
        }

        private static void FillRectTopDown(Color32[] pixels, int w, int h, int x, int yTop, int rw, int rh, Color32 col)
        {
            for (int dy = 0; dy < rh; dy++)
            {
                for (int dx = 0; dx < rw; dx++)
                    SetPixelTopDown(pixels, w, h, x + dx, yTop + dy, col);
            }
        }

        private static void BlitBitMatrix(Color32[] pixels, int w, int h, BitMatrix matrix, int dstX, int dstYTop, Color32 dark)
        {
            for (int y = 0; y < matrix.Height; y++)
            {
                for (int x = 0; x < matrix.Width; x++)
                {
                    if (matrix[x, y])
                        SetPixelTopDown(pixels, w, h, dstX + x, dstYTop + y, dark);
                }
            }
        }

        private static void DrawCellCutMarks(Color32[] pixels, int w, int h, int x, int y, int cw, int ch, Color32 col)
        {
            const int arm = 48;
            const int t = 3;
            // Top-left
            FillRectTopDown(pixels, w, h, x, y, arm, t, col);
            FillRectTopDown(pixels, w, h, x, y, t, arm, col);
            // Top-right
            FillRectTopDown(pixels, w, h, x + cw - arm, y, arm, t, col);
            FillRectTopDown(pixels, w, h, x + cw - t, y, t, arm, col);
            // Bottom-left
            FillRectTopDown(pixels, w, h, x, y + ch - t, arm, t, col);
            FillRectTopDown(pixels, w, h, x, y + ch - arm, t, arm, col);
            // Bottom-right
            FillRectTopDown(pixels, w, h, x + cw - arm, y + ch - t, arm, t, col);
            FillRectTopDown(pixels, w, h, x + cw - t, y + ch - arm, t, arm, col);
        }

        private static string Truncate(string s, int maxLen)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            return s.Length <= maxLen ? s : s.Substring(0, maxLen - 3) + "...";
        }

        // ------------------------------------------------------------------
        //  Minimal Self-Contained 5x7 Bitmap Font (zero external font deps)
        // ------------------------------------------------------------------
        private static void DrawTextCentered(Color32[] pixels, int w, int h, string text, int centerX, int topY, int scale, Color32 col)
        {
            if (string.IsNullOrEmpty(text)) return;
            int charAdvance = 6 * scale;
            int totalW = text.Length * charAdvance - scale;
            int startX = centerX - totalW / 2;

            for (int i = 0; i < text.Length; i++)
            {
                byte[] rows = GetGlyph5x7(text[i]);
                int gx = startX + i * charAdvance;
                for (int r = 0; r < 7; r++)
                {
                    byte bits = rows[r];
                    for (int c = 0; c < 5; c++)
                    {
                        if ((bits & (1 << (4 - c))) != 0)
                            FillRectTopDown(pixels, w, h, gx + c * scale, topY + r * scale, scale, scale, col);
                    }
                }
            }
        }

        private static readonly byte[] BlankGlyph = { 0, 0, 0, 0, 0, 0, 0 };
        private static readonly Dictionary<char, byte[]> Font5x7 = new Dictionary<char, byte[]>
        {
            ['A'] = new byte[] { 0x0E, 0x11, 0x11, 0x1F, 0x11, 0x11, 0x11 },
            ['B'] = new byte[] { 0x1E, 0x11, 0x11, 0x1E, 0x11, 0x11, 0x1E },
            ['C'] = new byte[] { 0x0E, 0x11, 0x10, 0x10, 0x10, 0x11, 0x0E },
            ['D'] = new byte[] { 0x1E, 0x11, 0x11, 0x11, 0x11, 0x11, 0x1E },
            ['E'] = new byte[] { 0x1F, 0x10, 0x10, 0x1E, 0x10, 0x10, 0x1F },
            ['F'] = new byte[] { 0x1F, 0x10, 0x10, 0x1E, 0x10, 0x10, 0x10 },
            ['G'] = new byte[] { 0x0E, 0x11, 0x10, 0x17, 0x11, 0x11, 0x0F },
            ['H'] = new byte[] { 0x11, 0x11, 0x11, 0x1F, 0x11, 0x11, 0x11 },
            ['I'] = new byte[] { 0x0E, 0x04, 0x04, 0x04, 0x04, 0x04, 0x0E },
            ['J'] = new byte[] { 0x07, 0x02, 0x02, 0x02, 0x02, 0x12, 0x0C },
            ['K'] = new byte[] { 0x11, 0x12, 0x14, 0x18, 0x14, 0x12, 0x11 },
            ['L'] = new byte[] { 0x10, 0x10, 0x10, 0x10, 0x10, 0x10, 0x1F },
            ['M'] = new byte[] { 0x11, 0x1B, 0x15, 0x15, 0x11, 0x11, 0x11 },
            ['N'] = new byte[] { 0x11, 0x19, 0x15, 0x13, 0x11, 0x11, 0x11 },
            ['O'] = new byte[] { 0x0E, 0x11, 0x11, 0x11, 0x11, 0x11, 0x0E },
            ['P'] = new byte[] { 0x1E, 0x11, 0x11, 0x1E, 0x10, 0x10, 0x10 },
            ['Q'] = new byte[] { 0x0E, 0x11, 0x11, 0x11, 0x15, 0x12, 0x0D },
            ['R'] = new byte[] { 0x1E, 0x11, 0x11, 0x1E, 0x14, 0x12, 0x11 },
            ['S'] = new byte[] { 0x0F, 0x10, 0x10, 0x0E, 0x01, 0x01, 0x1E },
            ['T'] = new byte[] { 0x1F, 0x04, 0x04, 0x04, 0x04, 0x04, 0x04 },
            ['U'] = new byte[] { 0x11, 0x11, 0x11, 0x11, 0x11, 0x11, 0x0E },
            ['V'] = new byte[] { 0x11, 0x11, 0x11, 0x11, 0x11, 0x0A, 0x04 },
            ['W'] = new byte[] { 0x11, 0x11, 0x11, 0x15, 0x15, 0x1B, 0x11 },
            ['X'] = new byte[] { 0x11, 0x11, 0x0A, 0x04, 0x0A, 0x11, 0x11 },
            ['Y'] = new byte[] { 0x11, 0x11, 0x0A, 0x04, 0x04, 0x04, 0x04 },
            ['Z'] = new byte[] { 0x1F, 0x01, 0x02, 0x04, 0x08, 0x10, 0x1F },
            ['0'] = new byte[] { 0x0E, 0x11, 0x13, 0x15, 0x19, 0x11, 0x0E },
            ['1'] = new byte[] { 0x04, 0x0C, 0x04, 0x04, 0x04, 0x04, 0x0E },
            ['2'] = new byte[] { 0x0E, 0x11, 0x01, 0x06, 0x08, 0x10, 0x1F },
            ['3'] = new byte[] { 0x1E, 0x01, 0x01, 0x0E, 0x01, 0x01, 0x1E },
            ['4'] = new byte[] { 0x02, 0x06, 0x0A, 0x12, 0x1F, 0x02, 0x02 },
            ['5'] = new byte[] { 0x1F, 0x10, 0x1E, 0x01, 0x01, 0x11, 0x0E },
            ['6'] = new byte[] { 0x06, 0x08, 0x10, 0x1E, 0x11, 0x11, 0x0E },
            ['7'] = new byte[] { 0x1F, 0x01, 0x02, 0x04, 0x08, 0x08, 0x08 },
            ['8'] = new byte[] { 0x0E, 0x11, 0x11, 0x0E, 0x11, 0x11, 0x0E },
            ['9'] = new byte[] { 0x0E, 0x11, 0x11, 0x0F, 0x01, 0x02, 0x0C },
            ['-'] = new byte[] { 0x00, 0x00, 0x00, 0x1F, 0x00, 0x00, 0x00 },
            ['_'] = new byte[] { 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x1F },
            ['|'] = new byte[] { 0x04, 0x04, 0x04, 0x04, 0x04, 0x04, 0x04 },
            ['/'] = new byte[] { 0x01, 0x02, 0x02, 0x04, 0x08, 0x08, 0x10 },
            [':'] = new byte[] { 0x00, 0x04, 0x04, 0x00, 0x04, 0x04, 0x00 },
            ['.'] = new byte[] { 0x00, 0x00, 0x00, 0x00, 0x00, 0x0C, 0x0C },
            ['('] = new byte[] { 0x02, 0x04, 0x08, 0x08, 0x08, 0x04, 0x02 },
            [')'] = new byte[] { 0x08, 0x04, 0x02, 0x02, 0x02, 0x04, 0x08 },
            ['['] = new byte[] { 0x0E, 0x08, 0x08, 0x08, 0x08, 0x08, 0x0E },
            [']'] = new byte[] { 0x0E, 0x02, 0x02, 0x02, 0x02, 0x02, 0x0E },
            ['%'] = new byte[] { 0x19, 0x1A, 0x02, 0x04, 0x08, 0x0B, 0x13 },
            ['\''] = new byte[] { 0x04, 0x04, 0x08, 0x00, 0x00, 0x00, 0x00 },
            [' '] = BlankGlyph
        };

        private static byte[] GetGlyph5x7(char c)
        {
            char upper = char.ToUpperInvariant(c);
            byte[] rows;
            return Font5x7.TryGetValue(upper, out rows) ? rows : BlankGlyph;
        }
    }
}
