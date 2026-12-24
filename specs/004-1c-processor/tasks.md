# Tasks: внешняя обработка 1С
## Phase 1: Setup
- [x] T001 Зафиксировать контракт в specs/004-1c-processor/contracts/processor.md.
## Phase 2: Foundational
- [x] T002 Добавить проверки SC-01–03 в tests/ProcessorChecks.cs и tests/Program.cs.
## Phase 3: User Story 1 — Работа в 1С
Тест структуры и привязки модуля.
- [x] T003 [P] [US1] Генерировать оба типа проекта в src/ReportProject.cs (FR-01,05).
## Phase 4: User Story 2 — Проверка
Тест ограниченного запроса и пересылки сведений.
- [x] T004 [P] [US2] Добавить проверку и вывод структуры в src/Report.bsl (FR-02,03,04).
- [x] T005 [US2] Разбирать сведения из обработки локально в src/OneC.cs (FR-03).
## Phase 5: User Story 3 — Экспорт
Независимая проверка двух режимов.
- [x] T006 [US3] Добавить переключатель и связать создание и экспорт в src/MainWindow.xaml и src/OneCView.cs (FR-05).
## Phase 6: Polish
- [x] T007 Проверить сборку, исходники и обновить README.md.
## Dependencies & Execution Order
T001 → T002 → T003 и T004 параллельно → T005 → T006 → T007.
## Implementation Strategy
Контракт, проверки, форматы, интерфейс и выпуск.
