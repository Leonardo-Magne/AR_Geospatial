using System;
using UnityEngine;

namespace GeospatialAR.Data
{
    public enum GeoAnchorType
    {
        Terrain,
        Wgs84,
        Rooftop
    }

    [Serializable]
    public class GeoPointEntry
    {
        [Tooltip("Подпись над маркером")]
        public string title = "Точка интереса";

        [Tooltip("Широта (правый клик на Google Картах -> первое число)")]
        public double latitude;

        [Tooltip("Долгота (правый клик на Google Картах -> второе число)")]
        public double longitude;

        [Tooltip("Смещение по высоте в метрах (для Terrain: 0 = на земле, +1.5 = парит над землёй)")]
        public double altitudeOffset = 0.0;

        [Tooltip("Рекомендуемый тип якоря")]
        public GeoAnchorType anchorType = GeoAnchorType.Terrain;

        [Tooltip("Включи только если вручную знаешь абсолютную высоту WGS84 над эллипсоидом")]
        public bool useAbsoluteWgs84Altitude = false;
    }
}