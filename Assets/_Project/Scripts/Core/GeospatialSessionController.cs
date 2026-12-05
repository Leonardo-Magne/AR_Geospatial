using System.Collections;
using Google.XR.ARCoreExtensions;
using UnityEngine;
using UnityEngine.Android;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace GeospatialAR.Core
{
    /// <summary>
    /// Управляет жизненным циклом Geospatial-сессии: разрешениями, GPS, статусом Earth и проверкой VPS.
    /// </summary>
    public class GeospatialSessionController : MonoBehaviour
    {
        [Header("AR References")]
        [SerializeField] private ARSession arSession;
        [SerializeField] private AREarthManager earthManager;

        [Header("Auto VPS Check")]
        [SerializeField] private bool autoCheckVpsOnFirstFix = true;

        public AREarthManager EarthManager => earthManager;
        public bool HasLocationPermission { get; private set; }
        public bool IsLocationServiceRunning => Input.location.status == LocationServiceStatus.Running;
        public FeatureSupported GeospatialSupport { get; private set; } = FeatureSupported.Unknown;
        public VpsAvailability LastVpsAvailability { get; private set; } = VpsAvailability.Unknown;
        public bool IsCheckingVps { get; private set; }
        public string StatusMessage { get; private set; } = "Инициализация...";

        private bool _hasAutoCheckedVps;
        private Coroutine _vpsCoroutine;

        private void Awake()
        {
            // Не даём экрану гаснуть во время тестов на улице
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
        }

        private IEnumerator Start()
        {
            if (earthManager == null)
            {
                StatusMessage = "Ошибка: не назначен AREarthManager!";
                yield break;
            }

            // 1. Запрос точной геолокации на Android
#if UNITY_ANDROID && !UNITY_EDITOR
            bool wasGrantedInitially = Permission.HasUserAuthorizedPermission(Permission.FineLocation);
            if (!wasGrantedInitially)
            {
                StatusMessage = "Запрос разрешения геолокации...";
                Permission.RequestUserPermission(Permission.FineLocation);

                // Ждём ответа пользователя (максимум 15 секунд на итерацию)
                float waitTime = 0f;
                while (!Permission.HasUserAuthorizedPermission(Permission.FineLocation) && waitTime < 15f)
                {
                    waitTime += 0.25f;
                    yield return new WaitForSeconds(0.25f);
                }
            }

            HasLocationPermission = Permission.HasUserAuthorizedPermission(Permission.FineLocation);
            if (!HasLocationPermission)
            {
                StatusMessage = "Нет доступа к точной геолокации (Fine Location). Включи в настройках Android.";
                yield break;
            }

            // Если разрешение выдали только что — переинициализируем ARSession, чтобы ARCore подхватил GPS
            if (!wasGrantedInitially && arSession != null)
            {
                arSession.enabled = false;
                yield return null;
                arSession.enabled = true;
            }
#else
            HasLocationPermission = true;
#endif

            // 2. Запуск GPS-модуля устройства
            if (!Input.location.isEnabledByUser)
            {
                StatusMessage = "GPS выключен в системе. Включи «Местоположение» в шторке Android.";
            }
            else
            {
                Input.location.Start(1f, 0.5f);
                StatusMessage = "Запуск GPS и ARCore Earth...";
            }

            // 3. Ожидаем готовности проверки поддержки Geospatial
            while (ARSession.state == ARSessionState.None ||
                   ARSession.state == ARSessionState.CheckingAvailability ||
                   ARSession.state == ARSessionState.SessionInitializing)
            {
                yield return new WaitForSeconds(0.25f);
            }

            GeospatialSupport = earthManager.IsGeospatialModeSupported(GeospatialMode.Enabled);
            StatusMessage = GeospatialSupport == FeatureSupported.Supported
                ? "Geospatial поддерживается. Ожидание трекинга..."
                : $"Geospatial статус: {GeospatialSupport}";
        }

        private void Update()
        {
            if (earthManager == null || !HasLocationPermission)
            {
                return;
            }

            // Однократная автопроверка VPS, как только Earth перешёл в Tracking
            if (autoCheckVpsOnFirstFix && !_hasAutoCheckedVps &&
                earthManager.EarthState == EarthState.Enabled &&
                earthManager.EarthTrackingState == TrackingState.Tracking)
            {
                _hasAutoCheckedVps = true;
                RequestVpsCheck();
            }
        }

        /// <summary>
        /// Запускает асинхронную проверку доступности VPS (Street View) для текущих координат.
        /// </summary>
        public void RequestVpsCheck()
        {
            if (earthManager == null || IsCheckingVps)
            {
                return;
            }

            double lat;
            double lon;

            if (earthManager.EarthTrackingState == TrackingState.Tracking)
            {
                GeospatialPose pose = earthManager.CameraGeospatialPose;
                lat = pose.Latitude;
                lon = pose.Longitude;
            }
            else if (Input.location.status == LocationServiceStatus.Running)
            {
                // Фоллбэк на сырой GPS, если Earth ещё не откалибровался
                lat = Input.location.lastData.latitude;
                lon = Input.location.lastData.longitude;
            }
            else
            {
                StatusMessage = "Нет координат для проверки VPS.";
                return;
            }

            if (_vpsCoroutine != null)
            {
                StopCoroutine(_vpsCoroutine);
            }

            _vpsCoroutine = StartCoroutine(CheckVpsRoutine(lat, lon));
        }

        private IEnumerator CheckVpsRoutine(double latitude, double longitude)
        {
            IsCheckingVps = true;
            StatusMessage = "Проверка VPS для текущей точки...";

            VpsAvailabilityPromise promise = AREarthManager.CheckVpsAvailabilityAsync(latitude, longitude);
            yield return promise;

            if (promise.State == PromiseState.Done)
            {
                LastVpsAvailability = promise.Result;
                StatusMessage = $"VPS проверен: {LastVpsAvailability}";
            }
            else
            {
                StatusMessage = $"Ошибка проверки VPS (State: {promise.State})";
            }

            IsCheckingVps = false;
            _vpsCoroutine = null;
        }

        /// <summary>
        /// Возвращает азимут камеры (0° = Север, 90° = Восток, 180° = Юг, 270° = Запад) из EunRotation.
        /// </summary>
        public static float GetAzimuthDegrees(GeospatialPose pose)
        {
            // В системе EUN (East-Up-North) вектор +Z направлен на Север, +X — на Восток
            Vector3 forwardEun = pose.EunRotation * Vector3.forward;
            float azimuth = Mathf.Atan2(forwardEun.x, forwardEun.z) * Mathf.Rad2Deg;
            return (azimuth + 360f) % 360f;
        }

        private void OnDestroy()
        {
            if (Input.location.status == LocationServiceStatus.Running)
            {
                Input.location.Stop();
            }
        }
    }
}