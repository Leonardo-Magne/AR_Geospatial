using TMPro;
using UnityEngine;

namespace GeospatialAR.Visuals
{
    /// <summary>
    /// Отображает название точки, тип якоря и живую дистанцию до камеры.
    /// </summary>
    public class GeoMarkerView : MonoBehaviour
    {
        [SerializeField] private Transform labelPivot;
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private TMP_Text metaText;
        [SerializeField] private float distanceUpdateInterval = 0.2f;

        private string _anchorTag = "Anchor";
        private Transform _cameraTransform;
        private float _nextDistanceUpdate;

        public void Initialize(string title, string anchorTag)
        {
            _anchorTag = anchorTag;

            if (titleText != null)
            {
                titleText.text = title;
            }

            if (Camera.main != null)
            {
                _cameraTransform = Camera.main.transform;
            }

            UpdateDistanceLabel();
        }

        private void LateUpdate()
        {
            if (_cameraTransform == null)
            {
                if (Camera.main == null) return;
                _cameraTransform = Camera.main.transform;
            }

            // Поворот таблички лицом к пользователю по горизонтали (Billboard)
            if (labelPivot != null)
            {
                Vector3 toCamera = _cameraTransform.position - labelPivot.position;
                toCamera.y = 0f;
                if (toCamera.sqrMagnitude > 0.001f)
                {
                    labelPivot.rotation = Quaternion.LookRotation(-toCamera.normalized, Vector3.up);
                }
            }

            if (Time.unscaledTime >= _nextDistanceUpdate)
            {
                _nextDistanceUpdate = Time.unscaledTime + distanceUpdateInterval;
                UpdateDistanceLabel();
            }
        }

        private void UpdateDistanceLabel()
        {
            if (metaText == null || _cameraTransform == null)
            {
                return;
            }

            float dist = Vector3.Distance(_cameraTransform.position, transform.position);
            metaText.text = $"{_anchorTag} | {dist:F1} м";
        }
    }
}