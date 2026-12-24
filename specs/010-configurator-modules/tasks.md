# Задачи 010
## Подготовка
- [X] T001 Добавить контрольные кадры и сценарии SC-001–004 в tests/ConfiguratorChecks.cs и tests/Program.cs
## Основа
- [X] T002 Разделить конфигурацию и адрес модуля в src/ConfiguratorModule.cs и src/ProjectScreen.cs
## US1 (P1) Проверка четырёх видов и пропуск чужой цели
- [X] T003 [US1] Повторно находить цель и открывать модуль в src/ProjectWalk.cs, src/ProjectDesktop.cs и src/ConfiguratorDesktop.cs
## US2 (P1) Проверка цепочки вызовов
- [X] T004 [P] [US2] Определять процедуры и вызовы в src/BslLinks.cs
- [X] T005 [US2] Искать связанные адреса и показывать пропуски в src/ProjectSearch.cs, src/ConfiguratorSearch.cs и src/RdpDialog.xaml
## US3 (P1) Проверка группового переноса
- [X] T006 [US3] Подключить обзор и предложения BSL в src/ProjectView.cs, src/BatchDialog.xaml.cs и src/BatchProposals.cs
- [X] T007 [US3] Проверять пакет, вкладку и вставку в src/Batch.cs и src/RdpDesktop.cs
## Завершение
- [X] T008 Обновить README.md, проверить tests/Checks.csproj и сборку src/DeskGuide.csproj
## Зависимости и порядок
После тестов и основы T003 и T004 независимы. T005 объединяет их. US3 следует за US2, затем общая проверка.
