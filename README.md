# AR_Geospatial

Учебный проект по геопространственной AR-навигации на Android.

Приложение определяет геоположение камеры через ARCore Geospatial API и размещает AR-метки в реальном мире по координатам широты, долготы и высоты. Поддерживаются якоря Terrain, Rooftop и WGS84, а пользовательские метки сохраняются между запусками приложения.

## Технологии

- Unity 6.3 LTS — редактор `6000.3.29f1`
- AR Foundation `6.3.5`
- ARCore XR Plug-in `6.3.5`
- Google ARCore Extensions for Unity AR Foundation
- Google ARCore Geospatial API
- Google Cloud проект `MyARBasedGeospatial`
- Android SDK 25+; целевой SDK — 35
- Universal Render Pipeline
- TextMesh Pro

## Возможности

- Запрос точного разрешения Android на геолокацию.
- Запуск GPS и отслеживания ARCore Earth.
- Проверка поддержки режима Geospatial на устройстве.
- Проверка доступности VPS для текущего местоположения.
- Отображение широты, долготы, высоты, азимута и точности позиционирования.
- Размещение метки перед камерой на заданном расстоянии.
- Переключение типов якоря: `Terrain`, `Rooftop`, `WGS84`.
- Загрузка меток из базы `GeoPointsDatabase`.
- Автоматическое восстановление сохранённых меток при точном трекинге.
- Сохранение пользовательских меток в JSON-файл локального хранилища приложения.
- Предупреждение о недостаточной точности горизонтального положения и ориентации.
- Fallback с Terrain или Rooftop на WGS84 при неуспешном резолве якоря.

## Управление

- **Проверить VPS** — проверяет доступность Visual Positioning System для текущих координат.
- **Добавить перед собой** — создаёт метку на расстоянии `3 м` перед камерой.
- **Режим** — переключает режим якоря.
- **Точки базы** — загружает ближайшие метки из `GeoPointsDatabase`.
- **Очистить** — удаляет якоря со сцены и очищает сохранённый JSON.
- **HUD: Вкл/Выкл** — переключает отладочную панель телеметрии.

Интерфейс локализации показывает баннер до тех пор, пока ARCore Earth не начнёт отслеживание и точность положения не станет достаточной.

## Структура проекта

```text
Assets/
  Scenes/
    MainGeospatialScene.unity       Основная сцена приложения
  _Project/
    Art/
      Materials/                    Материалы визуального маркера
    Data/
      ARCoreExtensionsConfig.asset  Настройка Geospatial Extensions
      GeoPointsDatabase.asset       База географических точек
    Prefabs/
      GeoMarkerPrefab.prefab        Префаб метки с подписью
    Scripts/
      Core/
        GeospatialSessionController.cs
        GeoAnchorSpawner.cs
      Data/
        GeoPointEntry.cs
        GeoPointsDatabase.cs
      UI/
        GeospatialHudController.cs
      Visuals/
        GeoMarkerView.cs
```

Основная логика распределена по четырём компонентам:

- `GeospatialSessionController` управляет разрешениями, GPS, состояниями Earth и проверкой VPS.
- `GeoAnchorSpawner` создаёт и сохраняет якоря, загружает точки базы и очищает сцену.
- `GeospatialHudController` обновляет HUD и обработчики кнопок.
- `GeoMarkerView` поворачивает подпись к пользователю и показывает расстояние до метки.

## Подготовка Google Cloud

1. Откройте Google Cloud Console и выберите проект `MyARBasedGeospatial`.
2. Включите **ARCore Geospatial API**.
3. Создайте Android API-ключ и ограничьте его для приложения по package name и SHA-1 fingerprint.
4. В Unity откройте `Edit > Project Settings > XR Plug-in Management > ARCore Extensions`.
5. Включите Geospatial и укажите API-ключ проекта в настройках Android.
6. Проверьте package name приложения:

```text
com.vadimkrokhin.geospatial
```

Package name можно изменить в `Edit > Project Settings > Player > Other Settings > Identification`.

Не добавляйте закрытые ключи и локальные конфигурации в репозиторий. Для публикации используйте ограниченный Android API-ключ и отдельный SHA-1 для ключа подписи релиза.

## Запуск в Unity

1. Установите Unity Hub и Unity `6000.3.29f1` с модулями Android Build Support и Android SDK & NDK Tools.
2. Откройте папку проекта как Unity project.
3. Дождитесь установки пакетов через Package Manager.
4. В Build Settings выберите платформу Android и установите сцену `Assets/Scenes/MainGeospatialScene.unity`.
5. В `XR Plug-in Management` включите ARCore для Android.
6. Подключите физическое Android-устройство с поддержкой ARCore.
7. Нажмите **Build and Run** или соберите APK.

Сцену нельзя считать для этого проекта полноценно валидной в обычном Unity Editor-симуляторе: данные Earth и Geospatial-трекинг требуют физического Android-устройства, точной геолокации, камеры и камеры с поддержкой ARCore.

## Требования к устройству

- Android и поддерживаемое ARCore устройство.
- Включённые GPS/местоположение.
- Разрешение на точную геолокацию.
- Доступ в интернет.
- Желательно снять мобильное приложение с улицы с хорошим обзором неба и фасадами зданий.
- Минимальная версия Android соответствует настройке проекта `minSdk 25`.

Для стабильной локализации сначала дождитесь баннера калибровки и не двигайте телефон слишком быстро. VPS доступен не во всех местах.

## Настройка базы точек

Откройте `Assets/_Project/Data/GeoPointsDatabase.asset` и добавьте элементы в список `points`.

У каждой точки доступны:

| Поле | Назначение |
|---|---|
| `title` | Название метки |
| `latitude` | Широта в градусах WGS84 |
| `longitude` | Долгота в градусах WGS84 |
| `altitudeOffset` | Смещение высоты в метрах |
| `anchorType` | `Terrain`, `WGS84` или `Rooftop` |
| `useAbsoluteWgs84Altitude` | Использовать абсолютную высоту WGS84 вместо высоты камеры |

Текущая база содержит точки `Bykovskogo` и `Shool23` в координатах Костаная.

## Сохранённые метки

Пользовательские метки сохраняются в Android-персистентном хранилище проекта в файле:

```text
saved_geo_points.json
```

При следующем запуске метки загружаются автоматически, если текущее горизонтальное отклонение отслеживания Earth не превышает `15 м`. Метки базы точек из `GeoPointsDatabase.asset` не имеют предела сохранения в этом файл и загружаются отдельно.
