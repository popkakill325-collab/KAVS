# Wind VFX - URP — сторонний пакет

## Расположение и происхождение

Пакет хранится отдельно от KAVS runtime и от другого продукта Vefects:

Assets/ThirdParty/Vefects/WindVFX/

Поставщик: Vefects. Asset Store Product ID: 398182. В AssetOrigin исходных metadata указаны package name Wind VFX - URP, package version 1.0 и upload ID 972086. Версия сохранена как пришла в импорте; metadata другого продукта Free Interactive Water не использовались и не заменялись.

Wind VFX и Free Interactive Water — разные продукты одного поставщика:
- Wind VFX: Product ID 398182, отдельная папка WindVFX/.
- Free Interactive Water: Product ID 453944, папка FreeInteractiveWater/.

Их нельзя объединять по имени поставщика. У них разные составы, версии и назначения.

## Состав

- Demo/ — две демонстрационные сцены Wind VFX, thumbnail scene, demo prefabs и единственный C# helper Demo_TurningAround.cs.
- VFX/Materials/ — материалы для debris, petals, leaves, grass blades, dust и wind-flow effects.
- VFX/Meshes/ — четыре FBX-модели для эффектов.
- VFX/Particles/ — particle prefabs для лепестков, листьев, травяных фрагментов, пыли и потоков/следов.
- VFX/Shaders/ — URP particle, dust и wind-flow shaders.
- VFX/Textures/ — маски, debris textures, LUTs и noise textures.
- SFX/ — шесть WAV: два environmental loops, два wind loops и два one-shot события включения/выключения.
- _ Extra/_ READ ME/ — два PDF поставщика.

Это библиотека визуальных VFX-ресурсов. Наличие wind-flow particle effects и debris не означает наличие полноценной глобальной симуляции ветра, контроллера ветра для деревьев или интеграции с KAVS Grass/Trees. Единственный импортированный C# файл — demo helper вращения объекта; отдельного KAVS-facing wind runtime в этом пакете не обнаружено.

## Граница с KAVS

Пакет изолирован и пока не подключён к игровому runtime:

- Не заменяет и не изменяет Assets/Game/World/Grass/.
- Не изменяет Assets/Game/World/Trees/ и не является системой tree sway.
- Не связан с Assets/Game/World/Water/ или Assets/HardArtcore/ShoreLine/.
- Не добавляет зависимостей в Packages/manifest.json или Packages/packages-lock.json.
- Demo scenes и prefabs остаются в vendor-папке и не добавляются в Build Settings.

Использование отдельных эффектов в мире KAVS — отдельная интеграционная задача. Перед подключением необходимо проверить shader compilation, URP renderer compatibility, визуальную плотность и стоимость particle overdraw на целевой сцене.

## Unity metadata и Git LFS

Пакет перемещён из ошибочно выбранных импортных путей целиком, вместе с внутренними .meta. GUID не пересоздавались. Исходная metadata корневой папки Assets/Vefects/Wind VFX URP.meta перемещена в Assets/ThirdParty/Vefects/WindVFX.meta; metadata папки SFX также сохранена.

Бинарные звуки, модели и текстуры используют Git LFS. После clone/pull выполните:

    git lfs install
    git lfs pull

Перемещение сделано на уровне Git tree: blob SHA импортированных файлов сохранены. Содержимое LFS-объектов не перекодировалось.

## Статус проверки

- [x] Коммит импорта f6e3956 классифицирован: 209 новых файловых записей, без modified/deleted файлов.
- [x] Все 208 файлов Wind VFX отделены от ошибочных путей и собраны в Assets/ThirdParty/Vefects/WindVFX/.
- [x] Добавления, ошибочно попавшие в FreeInteractiveWater/, удалены оттуда; Water subtree восстановлен к SHA до импорта Wind VFX.
- [x] Исходные .meta и GUID пакета сохранены при перемещении.
- [x] Не выполнялась замена материалов или других файлов Free Interactive Water; 56 ранее обсуждавшихся replacement-кандидатов не входят в diff этого коммита.
- [x] KAVS Grass, Trees, Water, ShoreLine и Package Manager files не изменены.
- [ ] Проверить импорт и компиляцию в Unity Editor 6000.7.0f1 / URP 17.7.0.
- [ ] Открыть обе Demo scenes после git lfs pull и проверить particle prefabs, shaders и SFX.
- [ ] Измерить GPU cost, overdraw и draw calls на целевом renderer до любого runtime-подключения.

Репозиторная проверка не заменяет Unity Editor, Play Mode и GPU Profiler. До завершения этих проверок Wind VFX считается изолированным vendor source, а не утверждённой runtime-системой KAVS.
