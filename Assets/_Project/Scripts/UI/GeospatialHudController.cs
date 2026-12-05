using System.Text;
using GeospatialAR.Core;
using Google.XR.ARCoreExtensions;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace GeospatialAR.UI
{
    /// <summary>
    /// Управляет Debug HUD, UX-баннером калибровки локализации и кнопками спавна якорей.
    /// </summary>
    public class GeospatialHudController : MonoBehaviour
    {
        [Header("Dependencies")]
        [SerializeField] private GeospatialSessionController sessionController;
        [SerializeField] private GeoAnchorSpawner anchorSpawner;

        [Header("Debug HUD")]
        [SerializeField] private GameObject debugHudPanel;
        [SerializeField] private TMP_Text telemetryText;
        [SerializeField] private Button toggleDebugHudButton;
        [SerializeField] private TMP_Text toggleDebugHudLabel;

        [Header("Localization UX Banner")]
        [SerializeField] private GameObject localizationBannerPanel;
        [SerializeField] private Image localizationBannerBackground;
        [SerializeField] private TMP_Text localizationBannerText;
        [SerializeField] private double goodHorizontalAccuracyMeters = 6.0;
        [SerializeField] private double goodYawAccuracyDegrees = 20.0;
        [SerializeField] private float hideReadyBannerAfterSeconds = 3.0f;

        [Header("Action Buttons")]
        [SerializeField] private Button checkVpsButton;
        [SerializeField] private Button spawnFrontButton;
        [SerializeField] private Button cycleModeButton;
        [SerializeField] private TMP_Text cycleModeButtonLabel;
        [SerializeField] private Button spawnDbButton;
        [SerializeField] private Button clearAnchorsButton;

        [Header("Refresh")]
        [SerializeField] private float refreshIntervalSeconds = 0.2f;

        private static readonly Color ColorError = new Color(0.65f, 0.12f, 0.12f, 0.85f);
        private static readonly Color ColorWarning = new Color(0.70f, 0.45f, 0.05f, 0.85f);
        private static readonly Color ColorReady = new Color(0.10f, 0.50f, 0.24f, 0.85f);

        private readonly StringBuilder _sb = new StringBuilder(640);
        private float _nextRefreshTime;
        private float _readySinceTime = -1f;
        private bool _isDebugHudVisible = true;

        private void OnEnable()
        {
            if (checkVpsButton != null) checkVpsButton.onClick.AddListener(OnCheckVpsClicked);
            if (spawnFrontButton != null) spawnFrontButton.onClick.AddListener(OnSpawnFrontClicked);
            if (cycleModeButton != null) cycleModeButton.onClick.AddListener(OnCycleModeClicked);
            if (spawnDbButton != null) spawnDbButton.onClick.AddListener(OnSpawnDbClicked);
            if (clearAnchorsButton != null) clearAnchorsButton.onClick.AddListener(OnClearClicked);
            if (toggleDebugHudButton != null) toggleDebugHudButton.onClick.AddListener(OnToggleDebugHudClicked);

            UpdateModeButtonText();
            UpdateDebugToggleText();
        }

        private void OnDisable()
        {
            if (checkVpsButton != null) checkVpsButton.onClick.RemoveListener(OnCheckVpsClicked);
            if (spawnFrontButton != null) spawnFrontButton.onClick.RemoveListener(OnSpawnFrontClicked);
            if (cycleModeButton != null) cycleModeButton.onClick.RemoveListener(OnCycleModeClicked);
            if (spawnDbButton != null) spawnDbButton.onClick.RemoveListener(OnSpawnDbClicked);
            if (clearAnchorsButton != null) clearAnchorsButton.onClick.RemoveListener(OnClearClicked);
            if (toggleDebugHudButton != null) toggleDebugHudButton.onClick.RemoveListener(OnToggleDebugHudClicked);
        }

        private void Update()
        {
            if (Time.unscaledTime < _nextRefreshTime) return;
            _nextRefreshTime = Time.unscaledTime + refreshIntervalSeconds;

            RefreshLocalizationBanner();
            if (_isDebugHudVisible)
            {
                RefreshTelemetry();
            }
        }

        private void OnCheckVpsClicked() => sessionController?.RequestVpsCheck();
        private void OnSpawnFrontClicked() => anchorSpawner?.SpawnMarkerInFront();
        private void OnSpawnDbClicked() => anchorSpawner?.SpawnDatabasePoints();
        private void OnClearClicked() => anchorSpawner?.ClearAllAnchors();

        private void OnCycleModeClicked()
        {
            if (anchorSpawner == null) return;
            anchorSpawner.CycleAnchorMode();
            UpdateModeButtonText();
        }

        private void OnToggleDebugHudClicked()
        {
            _isDebugHudVisible = !_isDebugHudVisible;
            if (debugHudPanel != null)
            {
                debugHudPanel.SetActive(_isDebugHudVisible);
            }
            UpdateDebugToggleText();
        }

        private void UpdateModeButtonText()
        {
            if (cycleModeButtonLabel != null && anchorSpawner != null)
            {
                cycleModeButtonLabel.text = $"Режим: {anchorSpawner.SelectedMode}";
            }
        }

        private void UpdateDebugToggleText()
        {
            if (toggleDebugHudLabel != null)
            {
                toggleDebugHudLabel.text = _isDebugHudVisible ? "HUD: Вкл" : "HUD: Выкл";
            }
        }

        private void RefreshLocalizationBanner()
        {
            if (localizationBannerPanel == null || localizationBannerText == null || sessionController == null)
            {
                return;
            }

            AREarthManager earth = sessionController.EarthManager;
            if (earth == null || earth.EarthState != EarthState.Enabled || earth.EarthTrackingState != TrackingState.Tracking)
            {
                _readySinceTime = -1f;
                localizationBannerPanel.SetActive(true);
                SetBannerStyle(ColorError, "Поиск GPS и ARCore Earth… Выйдите на открытое пространство.");
                return;
            }

            GeospatialPose pose = earth.CameraGeospatialPose;
            bool isAccurate = pose.HorizontalAccuracy <= goodHorizontalAccuracyMeters &&
                              pose.OrientationYawAccuracy <= goodYawAccuracyDegrees;

            if (!isAccurate)
            {
                _readySinceTime = -1f;
                localizationBannerPanel.SetActive(true);
                SetBannerStyle(
                    ColorWarning,
                    $"Наведите камеру на фасады зданий (±{pose.HorizontalAccuracy:F1} м, ±{pose.OrientationYawAccuracy:F0}°)");
                return;
            }

            if (_readySinceTime < 0f)
            {
                _readySinceTime = Time.unscaledTime;
            }

            if (Time.unscaledTime - _readySinceTime <= hideReadyBannerAfterSeconds)
            {
                localizationBannerPanel.SetActive(true);
                SetBannerStyle(ColorReady, $"Локализация откалибрована (±{pose.HorizontalAccuracy:F1} м)");
            }
            else
            {
                localizationBannerPanel.SetActive(false);
            }
        }

        private void SetBannerStyle(Color bgColor, string message)
        {
            if (localizationBannerBackground != null)
            {
                localizationBannerBackground.color = bgColor;
            }
            localizationBannerText.text = message;
        }

        private void RefreshTelemetry()
        {
            if (telemetryText == null || sessionController == null) return;

            AREarthManager earthManager = sessionController.EarthManager;
            _sb.Clear();

            _sb.AppendLine("<b>GEOSPATIAL DEBUG HUD</b>");
            _sb.AppendLine($"AR Session: {ARSession.state} | GPS: {Input.location.status}");

            if (earthManager == null)
            {
                _sb.AppendLine("<color=#F87171>AREarthManager не назначен</color>");
                telemetryText.text = _sb.ToString();
                return;
            }

            EarthState earthState = earthManager.EarthState;
            TrackingState trackingState = earthManager.EarthTrackingState;

            string earthColor = earthState == EarthState.Enabled ? "#4ADE80" : "#F87171";
            string trackColor = trackingState == TrackingState.Tracking ? "#4ADE80" : "#FACC15";

            _sb.AppendLine($"EarthState: <color={earthColor}>{earthState}</color> | Track: <color={trackColor}>{trackingState}</color>");

            string vpsText = sessionController.IsCheckingVps
                ? "<color=#FACC15>Checking...</color>"
                : FormatVpsStatus(sessionController.LastVpsAvailability);
            _sb.AppendLine($"VPS: {vpsText}");

            if (earthState == EarthState.Enabled && trackingState == TrackingState.Tracking)
            {
                GeospatialPose pose = earthManager.CameraGeospatialPose;
                float azimuth = GeospatialSessionController.GetAzimuthDegrees(pose);

                string hAccColor = pose.HorizontalAccuracy <= 2.5 ? "#4ADE80"
                    : (pose.HorizontalAccuracy <= 10.0 ? "#FACC15" : "#F87171");
                string yawColor = pose.OrientationYawAccuracy <= 10.0 ? "#4ADE80"
                    : (pose.OrientationYawAccuracy <= 25.0 ? "#FACC15" : "#F87171");

                _sb.AppendLine($"Lat: <b>{pose.Latitude:F6}</b> | Lon: <b>{pose.Longitude:F6}</b>");
                _sb.AppendLine($"Alt: {pose.Altitude:F1} м | Azimuth: {azimuth:F1}°");
                _sb.AppendLine($"H-Acc: <color={hAccColor}>±{pose.HorizontalAccuracy:F2} м</color> | Yaw-Acc: <color={yawColor}>±{pose.OrientationYawAccuracy:F1}°</color>");
            }
            else
            {
                _sb.AppendLine($"<i>{sessionController.StatusMessage}</i>");
            }

            if (anchorSpawner != null)
            {
                _sb.AppendLine($"Якорей: <b>{anchorSpawner.ActiveAnchorCount}</b> | Сохранено: <b>{anchorSpawner.SavedUserPointsCount}</b> (в работе: {anchorSpawner.PendingRequestsCount})");
                _sb.AppendLine($"<color=#93C5FD>{anchorSpawner.LastSpawnerStatus}</color>");
            }

            telemetryText.text = _sb.ToString();
        }

        private static string FormatVpsStatus(VpsAvailability status)
        {
            return status switch
            {
                VpsAvailability.Available => "<color=#4ADE80>Available</color>",
                VpsAvailability.Unavailable => "<color=#FACC15>Unavailable (GPS+VIO)</color>",
                VpsAvailability.Unknown => "Unknown",
                _ => $"<color=#F87171>{status}</color>"
            };
        }
    }
}