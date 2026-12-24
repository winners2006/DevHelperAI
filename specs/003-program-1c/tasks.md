# Tasks: Программирование в 1С
## Phase 1: Setup
- [x] T001 Встроить локальный анализатор в src/Native и src/DeskGuide.csproj.
## Phase 2: Foundational
- [x] T002 Задать проверки в tests/ProgrammingChecks.cs и tests/Program.cs.
## Phase 3: User Story 1 — Рабочее место
Проверка существующих сценариев и редактирования.
- [x] T003 [P] [US1] Обновить вкладку src/MainWindow.xaml и сохранность текста в src/OneCView.cs (FR-01,06).
- [x] T004 [P] [US1] Реализовать поиск метаданных и выбор документа в src/Report.bsl (FR-07).
## Phase 4: User Story 2 — Проверка
Независимая проверка исправлений, отклонения и отказа от внешней передачи.
- [x] T005 [US2] Реализовать проверку и предложения в src/BslCheck.cs (FR-02,03).
- [x] T006 [US2] Связать вывод исправлений с src/Providers.cs и src/OneCView.cs (FR-03,04).
## Phase 5: User Story 3 — Перенос
Проверка исходников отчёта и версии редактора.
- [x] T007 [US3] Формировать проект формы и копию BSL в src/ReportProject.cs и src/OneCView.cs (FR-05).
## Phase 6: Polish
- [x] T008 Прогнать tests/Checks.csproj, опубликовать EXE и дополнить README.md.
## Dependencies & Execution Order
T001 → T002 → T003 и T004 параллельно → T005 → T006 → T007 → T008.
## Implementation Strategy
Нативный анализатор, тесты, редактор и форма, проверка исходников, публикация.
