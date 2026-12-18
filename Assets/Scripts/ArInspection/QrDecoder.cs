using System;
using System.Collections.Generic;
using ZXing;
using ZXing.Common;

namespace CoalMineVR.ArInspection
{
    public struct QrPayloadParseResult
    {
        public bool Valid;
        public string ItemId;
        public string RawText;
    }

    /// <summary>
    /// Isolates all ZXing.Net calls and strict CMVR1|EQ|&lt;itemId&gt; QR payload parsing.
    /// Verified against zxing.unity.dll 0.16.11.0 (BarcodeReaderGeneric, DecodingOptions, RGBLuminanceSource.BitmapFormat.Gray8).
    /// </summary>
    public sealed class QrDecoder
    {
        private readonly BarcodeReaderGeneric reader;

        public QrDecoder()
        {
            reader = new BarcodeReaderGeneric
            {
                AutoRotate = false,
                TryInverted = true,
                Options = new DecodingOptions
                {
                    PossibleFormats = new List<BarcodeFormat> { BarcodeFormat.QR_CODE },
                    TryHarder = true,
                    TryInverted = true
                }
            };
        }

        /// <summary>
        /// Thread-safe per instance (single background worker thread) and touches no Unity APIs.
        /// </summary>
        public string DecodeGrayscale(byte[] grayBytes, int width, int height)
        {
            if (grayBytes == null || width <= 0 || height <= 0) return null;
            if (grayBytes.Length < width * height) return null;

            try
            {
                Result result = reader.Decode(grayBytes, width, height, RGBLuminanceSource.BitmapFormat.Gray8);
                return result != null ? result.Text : null;
            }
            catch
            {
                return null;
            }
        }

        public static QrPayloadParseResult ParsePayload(string rawText, CatalogLoadResult catalog)
        {
            QrPayloadParseResult invalid = new QrPayloadParseResult
            {
                Valid = false,
                ItemId = string.Empty,
                RawText = rawText ?? string.Empty
            };

            if (string.IsNullOrWhiteSpace(rawText))
                return invalid;

            string[] parts = rawText.Trim().Split('|');
            if (parts.Length != 3)
                return invalid;

            string expectedPrefix = catalog != null && catalog.Catalog != null && catalog.Catalog.settings != null &&
                                    !string.IsNullOrEmpty(catalog.Catalog.settings.qrPrefix)
                ? catalog.Catalog.settings.qrPrefix
                : "CMVR1";

            string expectedKind = catalog != null && catalog.Catalog != null && catalog.Catalog.settings != null &&
                                  !string.IsNullOrEmpty(catalog.Catalog.settings.qrKind)
                ? catalog.Catalog.settings.qrKind
                : "EQ";

            if (!string.Equals(parts[0], expectedPrefix, StringComparison.Ordinal))
                return invalid;

            if (!string.Equals(parts[1], expectedKind, StringComparison.Ordinal))
                return invalid;

            string itemId = parts[2].Trim();
            if (string.IsNullOrEmpty(itemId) || catalog == null || !catalog.Loaded)
                return invalid;

            InspectionItem item = catalog.FindById(itemId);
            if (item == null || !item.qrEnabled)
                return invalid;

            return new QrPayloadParseResult
            {
                Valid = true,
                ItemId = item.id,
                RawText = rawText
            };
        }
    }
}
