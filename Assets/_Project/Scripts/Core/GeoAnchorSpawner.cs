using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using GeospatialAR.Data;
using GeospatialAR.Visuals;
using Google.XR.ARCoreExtensions;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace GeospatialAR.Core
{
    /// <summary>
    /// Создаёт Geospatial-якоря (Terrain / Rooftop / WGS84) с fallback на WGS84
    /// и сохраняет пользовательские метки между запусками в JSON.
    /// </summary>
    public class GeoAnchorSpawner : MonoBehaviour
    {
        [Serializable]
        private class SavedPointsWrapper
        {
            public List<GeoPointEntry> items = new List<GeoPointEntry>();
        }

        [Header("AR References")]
        [SerializeField] private GeospatialSessionController sessionController;
        [SerializeField] private ARAnchorManager anchorManager;

        [Header("Content")]
        [SerializeField] private GameObject markerPrefab;
        [SerializeField] private GeoPointsDatabase pointsDatabase;

        [Header("Placement Settings")]
        [SerializeField] private float quickSpawnDistanceMeters = 3.0f;
        [SerializeField] private float assumedEyeHeightMeters = 1.45f;
        [SerializeField] private float maxDatabaseSpawnDistanceMeters = 500f;

        [Header("Persistence")]
        [SerializeField] private bool autoLoadSavedOnTracking = true;
        [SerializeField] private float autoLoadMaxHorizontalAccuracy = 15.0f;

        public GeoAnchorType SelectedMode { get; private set; } = GeoAnchorType.Terrain;
        public int ActiveAnchorCount => _spawnedAnchors.Count;
        public int PendingRequestsCount { get; private set; }
        public int SavedUserPointsCount => _savedUserPoints.Count;
        public string LastSpawnerStatus { get; private set; } = "Готов к размещению";

        private readonly List<ARGeospatialAnchor> _spawnedAnchors = new List<ARGeospatialAnchor>();
        private readonly List<GeoPointEntry> _savedUserPoints = new List<GeoPointEntry>();
        private readonly HashSet<string> _spawnedDbKeys = new HashSet<string>();

        private string SaveFilePath => Path.Combine(Application.persistentDataPath, "saved_geo_points.json");
        private int _quickMarkerCounter;
        private int _clearGeneration;
        private bool _hasAutoLoadedSaved;

        private void Awake()
        {
            LoadSavedListFromDisk();
        }

        private void Update()
        {
            if (!autoLoadSavedOnTracking || _hasAutoLoadedSaved || _savedUserPoints.Count == 0)
            {
                return;
            }

            if (TryGetTrackingPose(out GeospatialPose pose, silent: true) &&
                pose.HorizontalAccuracy <= autoLoadMaxHorizontalAccuracy)
            {
                _hasAutoLoadedSaved = true;
                SpawnSavedUserPoints(pose);
            }
        }

        public void CycleAnchorMode()
        {
            SelectedMode = SelectedMode switch
            {
                GeoAnchorType.Terrain => GeoAnchorType.Wgs84,
                GeoAnchorType.Wgs84 => GeoAnchorType.Rooftop,
                _ => GeoAnchorType.Terrain
            };
            LastSpawnerStatus = $"Режим якоря: {SelectedMode}";
        }

        /// <summary>
        /// Ставит маркер на расстоянии quickSpawnDistanceMeters перед камерой и сохраняет его на диск.
        /// </summary>
        public void SpawnMarkerInFront()
        {
            if (!TryGetTrackingPose(out GeospatialPose cameraPose))
            {
                return;
            }

            Vector3 forwardEun = cameraPose.EunRotation * Vector3.forward;
            Vector3 flatForward = new Vector3(forwardEun.x, 0f, forwardEun.z);
            if (flatForward.sqrMagnitude < 0.0001f)
            {
                flatForward = Vector3.forward;
            }
            flatForward.Normalize();

            double deltaNorth = flatForward.z * quickSpawnDistanceMeters;
            double deltaEast = flatForward.x * quickSpawnDistanceMeters;

            double metersPerDegLon = 111320.0 * Math.Cos(cameraPose.Latitude * Mathf.Deg2Rad);
            double targetLat = cameraPose.Latitude + (deltaNorth / 111320.0);
            double targetLon = cameraPose.Longitude + (deltaEast / Math.Max(1.0, metersPerDegLon));

            Quaternion markerEunRot = Quaternion.LookRotation(-flatForward, Vector3.up);

            _quickMarkerCounter++;

            // Для WGS84 запоминаем реальную высоту над эллипсоидом, чтобы после перезапуска высота совпала
            bool saveAbsoluteAlt = SelectedMode == GeoAnchorType.Wgs84;
            double altValue = saveAbsoluteAlt ? (cameraPose.Altitude - assumedEyeHeightMeters) : 0.0;

            var entry = new GeoPointEntry
            {
                title = $"Метка #{_quickMarkerCounter}",
                latitude = targetLat,
                longitude = targetLon,
                altitudeOffset = altValue,
                anchorType = SelectedMode,
                useAbsoluteWgs84Altitude = saveAbsoluteAlt
            };

            _savedUserPoints.Add(entry);
            SaveListToDisk();

            StartCoroutine(SpawnEntryRoutine(entry, cameraPose, markerEunRot, _clearGeneration));
        }

        /// <summary>
        /// Спавнит точки из GeoPointsDatabase (без дубликатов при повторном нажатии).
        /// </summary>
        public void SpawnDatabasePoints()
        {
            if (pointsDatabase == null || pointsDatabase.points.Count == 0)
            {
                LastSpawnerStatus = "База точек пуста (GeoPointsDatabase).";
                return;
            }

            if (!TryGetTrackingPose(out GeospatialPose cameraPose))
            {
                return;
            }

            int queued = 0;
            int skippedFar = 0;
            int skippedDuplicate = 0;
            string firstHint = "";

            foreach (GeoPointEntry entry in pointsDatabase.points)
            {
                string key = $"{entry.title}_{entry.latitude:F6}_{entry.longitude:F6}";
                if (_spawnedDbKeys.Contains(key))
                {
                    skippedDuplicate++;
                    continue;
                }

                double dist = ComputeDistanceMeters(
                    cameraPose.Latitude, cameraPose.Longitude,
                    entry.latitude, entry.longitude);

                if (dist > maxDatabaseSpawnDistanceMeters)
                {
                    skippedFar++;
                    continue;
                }

                if (queued == 0)
                {
                    double dNorth = (entry.latitude - cameraPose.Latitude) * 111320.0;
                    double dEast = (entry.longitude - cameraPose.Longitude) * 111320.0 * Math.Cos(cameraPose.Latitude * Mathf.Deg2Rad);
                    double bearing = (Math.Atan2(dEast, dNorth) * Mathf.Rad2Deg + 360.0) % 360.0;
                    firstHint = $" ({entry.title}: {dist:F0} м, азимут {bearing:F0}°)";
                }

                _spawnedDbKeys.Add(key);
                queued++;
                StartCoroutine(SpawnEntryRoutine(entry, cameraPose, Quaternion.identity, _clearGeneration));
            }

            if (queued > 0)
            {
                LastSpawnerStatus = $"Спавн {queued} точек{firstHint}";
            }
            else if (skippedDuplicate > 0)
            {
                LastSpawnerStatus = $"Все ближайшие точки уже на сцене ({skippedDuplicate}).";
            }
            else
            {
                LastSpawnerStatus = $"Нет точек ближе {maxDatabaseSpawnDistanceMeters:F0} м (пропущено: {skippedFar}).";
            }
        }

        /// <summary>
        /// Удаляет все активные якоря на сцене и очищает сохранённые пользовательские метки.
        /// </summary>
        public void ClearAllAnchors()
        {
            _clearGeneration++;
            PendingRequestsCount = 0;

            for (int i = _spawnedAnchors.Count - 1; i >= 0; i--)
            {
                if (_spawnedAnchors[i] != null)
                {
                    Destroy(_spawnedAnchors[i].gameObject);
                }
            }

            _spawnedAnchors.Clear();
            _spawnedDbKeys.Clear();
            _savedUserPoints.Clear();
            _quickMarkerCounter = 0;

            if (File.Exists(SaveFilePath))
            {
                File.Delete(SaveFilePath);
            }

            LastSpawnerStatus = "Все якоря и сохранения очищены.";
        }

        private void SpawnSavedUserPoints(GeospatialPose cameraPose)
        {
            int loaded = 0;
            foreach (GeoPointEntry entry in _savedUserPoints)
            {
                double dist = ComputeDistanceMeters(
                    cameraPose.Latitude, cameraPose.Longitude,
                    entry.latitude, entry.longitude);

                if (dist > maxDatabaseSpawnDistanceMeters)
                {
                    continue;
                }

                loaded++;
                StartCoroutine(SpawnEntryRoutine(entry, cameraPose, Quaternion.identity, _clearGeneration));
            }

            if (loaded > 0)
            {
                LastSpawnerStatus = $"Восстановлено сохранённых меток: {loaded}";
            }
        }

        private void LoadSavedListFromDisk()
        {
            _savedUserPoints.Clear();
            if (!File.Exists(SaveFilePath))
            {
                return;
            }

            try
            {
                string json = File.ReadAllText(SaveFilePath);
                var wrapper = JsonUtility.FromJson<SavedPointsWrapper>(json);
                if (wrapper != null && wrapper.items != null)
                {
                    _savedUserPoints.AddRange(wrapper.items);
                    _quickMarkerCounter = _savedUserPoints.Count;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[GeoAnchorSpawner] Не удалось прочитать сохранения: {ex.Message}");
            }
        }

        private void SaveListToDisk()
        {
            try
            {
                var wrapper = new SavedPointsWrapper { items = _savedUserPoints };
                string json = JsonUtility.ToJson(wrapper, true);
                File.WriteAllText(SaveFilePath, json);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[GeoAnchorSpawner] Не удалось сохранить метки: {ex.Message}");
            }
        }

        private bool TryGetTrackingPose(out GeospatialPose pose, bool silent = false)
        {
            pose = default;

            if (sessionController == null || sessionController.EarthManager == null || anchorManager == null)
            {
                if (!silent) LastSpawnerStatus = "Ошибка: не привязаны ссылки в GeoAnchorSpawner.";
                return false;
            }

            AREarthManager earth = sessionController.EarthManager;
            if (earth.EarthState != EarthState.Enabled || earth.EarthTrackingState != TrackingState.Tracking)
            {
                if (!silent) LastSpawnerStatus = "Ожидание Earth Tracking...";
                return false;
            }

            pose = earth.CameraGeospatialPose;
            return true;
        }

        private IEnumerator SpawnEntryRoutine(
            GeoPointEntry entry,
            GeospatialPose cameraPose,
            Quaternion eunRotation,
            int generation)
        {
            PendingRequestsCount++;

            double fallbackWgs84Alt = entry.useAbsoluteWgs84Altitude
                ? entry.altitudeOffset
                : cameraPose.Altitude - assumedEyeHeightMeters + entry.altitudeOffset;

            ARGeospatialAnchor anchor = null;
            string resolvedTag = entry.anchorType.ToString();

            if (entry.anchorType == GeoAnchorType.Terrain)
            {
                LastSpawnerStatus = $"Резолв Terrain для «{entry.title}»...";
                ResolveAnchorOnTerrainPromise promise = anchorManager.ResolveAnchorOnTerrainAsync(
                    entry.latitude, entry.longitude, entry.altitudeOffset, eunRotation);

                yield return promise;

                if (generation != _clearGeneration)
                {
                    if (promise.State == PromiseState.Done && promise.Result.Anchor != null)
                        Destroy(promise.Result.Anchor.gameObject);
                    yield break;
                }

                if (promise.State == PromiseState.Done &&
                    promise.Result.TerrainAnchorState == TerrainAnchorState.Success &&
                    promise.Result.Anchor != null)
                {
                    anchor = promise.Result.Anchor;
                    resolvedTag = "Terrain";
                }
                else
                {
                    string reason = promise.State == PromiseState.Done
                        ? promise.Result.TerrainAnchorState.ToString()
                        : promise.State.ToString();

                    anchor = anchorManager.AddAnchor(entry.latitude, entry.longitude, fallbackWgs84Alt, eunRotation);
                    resolvedTag = "WGS84 (fallback)";
                    LastSpawnerStatus = $"Terrain ({reason}) -> fallback на WGS84";
                }
            }
            else if (entry.anchorType == GeoAnchorType.Rooftop)
            {
                LastSpawnerStatus = $"Резолв Rooftop для «{entry.title}»...";
                ResolveAnchorOnRooftopPromise promise = anchorManager.ResolveAnchorOnRooftopAsync(
                    entry.latitude, entry.longitude, entry.altitudeOffset, eunRotation);

                yield return promise;

                if (generation != _clearGeneration)
                {
                    if (promise.State == PromiseState.Done && promise.Result.Anchor != null)
                        Destroy(promise.Result.Anchor.gameObject);
                    yield break;
                }

                if (promise.State == PromiseState.Done &&
                    promise.Result.RooftopAnchorState == RooftopAnchorState.Success &&
                    promise.Result.Anchor != null)
                {
                    anchor = promise.Result.Anchor;
                    resolvedTag = "Rooftop";
                }
                else
                {
                    string reason = promise.State == PromiseState.Done
                        ? promise.Result.RooftopAnchorState.ToString()
                        : promise.State.ToString();

                    anchor = anchorManager.AddAnchor(entry.latitude, entry.longitude, fallbackWgs84Alt, eunRotation);
                    resolvedTag = "WGS84 (fallback)";
                    LastSpawnerStatus = $"Rooftop ({reason}) -> fallback на WGS84";
                }
            }
            else
            {
                anchor = anchorManager.AddAnchor(entry.latitude, entry.longitude, fallbackWgs84Alt, eunRotation);
                resolvedTag = "WGS84";
            }

            PendingRequestsCount = Mathf.Max(0, PendingRequestsCount - 1);

            if (anchor == null)
            {
                LastSpawnerStatus = $"Не удалось создать якорь для «{entry.title}».";
                yield break;
            }

            _spawnedAnchors.Add(anchor);
            AttachMarkerVisual(anchor, entry.title, resolvedTag);

            if (!resolvedTag.Contains("fallback"))
            {
                LastSpawnerStatus = $"Создан якорь [{resolvedTag}]: {entry.title}";
            }
        }

        private void AttachMarkerVisual(ARGeospatialAnchor anchor, string title, string anchorTag)
        {
            if (markerPrefab == null)
            {
                return;
            }

            GameObject visual = Instantiate(markerPrefab, anchor.transform);
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;

            if (visual.TryGetComponent(out GeoMarkerView view))
            {
                view.Initialize(title, anchorTag);
            }
        }

        private static double ComputeDistanceMeters(double lat1, double lon1, double lat2, double lon2)
        {
            const double earthRadius = 6371000.0;
            double dLat = (lat2 - lat1) * Mathf.Deg2Rad;
            double dLon = (lon2 - lon1) * Mathf.Deg2Rad;
            double a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                       Math.Cos(lat1 * Mathf.Deg2Rad) * Math.Cos(lat2 * Mathf.Deg2Rad) *
                       Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
            double c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
            return earthRadius * c;
        }
    }
}