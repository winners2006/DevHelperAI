# Tasks: Отчёт по реализациям
## Phase 1: Setup
- [x] T001 Встроить модуль в src/DeskGuide.csproj.
## Phase 2: Foundational
- [x] T002 Подготовить проверки SC-01–04 в tests/ReportChecks.cs и tests/Program.cs.
## Phase 3: User Story 1 — Контекст (P1)
Независимая проверка двух конфигураций и пустого экрана.
- [x] T003 [US1] Разобрать видимые признаки конфигурации в src/OneC.cs (FR-01).
## Phase 4: User Story 2 — Отчёт (P1)
Проверка трёх заданий и изолированного создания файла.
- [x] T004 [P] [US2] Реализовать модуль формы с проверкой документов и полей в src/Report.bsl (FR-03,04).
- [x] T005 [P] [US2] Добавить вкладку и сохранение BSL в src/MainWindow.xaml и src/OneCView.cs (FR-05).
- [x] T006 [US2] Подключить команду и маршрутизацию в src/MainWindow.xaml.cs и src/OneC.cs (FR-02,06).
## Phase 5: User Story 3 — Границы распознавания (P2)
Проверка противоречий и сброса.
- [x] T007 [US3] Проверять конфликты, сбрасывать контекст и объяснять ограничения в src/OneC.cs и src/OneCView.cs (FR-04).
## Phase 6: Polish
- [x] T008 Выполнить тесты, сборку и дополнить README.md.
## Dependencies & Execution Order
T001 → T002 → T003 → T004 и T005 параллельно → T006 → T007 → T008.
## Implementation Strategy
Проверки, анализ, форма, интеграция, проверка ограничений.
