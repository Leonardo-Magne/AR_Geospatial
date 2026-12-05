using System.Collections.Generic;
using UnityEngine;

namespace GeospatialAR.Data
{
    [CreateAssetMenu(fileName = "GeoPointsDatabase", menuName = "Geospatial AR/Points Database")]
    public class GeoPointsDatabase : ScriptableObject
    {
        public List<GeoPointEntry> points = new List<GeoPointEntry>();
    }
}