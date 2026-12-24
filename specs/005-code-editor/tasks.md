# Tasks: Программирование
## Phase 1: Setup
- [x] T001 Встроить пять грамматик и лицензии в src/Native и src/DeskGuide.csproj.
## Phase 2: Foundational
- [x] T002 Подготовить проверки в tests/CodeChecks.cs, tests/Program.cs, tests/Checks.csproj.
## Phase 3: User Story 1 — Контекст
Тест выбора языков и чтения отдельного контекста.
- [x] T003 [P] [US1] Определить язык в src/CodeLanguage.cs (FR-02).
- [x] T004 [P] [US1] Заменить вкладку и маршруты в src/MainWindow.xaml и src/MainWindow.xaml.cs (FR-01,03,06).
## Phase 4: User Story 2 — Проверка
Тест двух примеров на язык, сохранения и точного копирования.
- [x] T005 [US2] Включить разбор и хранение кода в src/BslCheck.cs и src/CodeEditor.cs (FR-04).
## Phase 5: User Story 3 — Задачи ИИ
Тест отказа, изменения, создания и отмены.
- [x] T006 [US3] Реализовать проверяемые предложения в src/Providers.cs и src/CodeEditor.cs (FR-05).
## Phase 6: Polish
- [x] T007 Обновить README.md, проверить tests/Checks.csproj и выпуск.
## Dependencies & Execution Order
T001 → T002 → T003 и T004 параллельно → T005 → T006 → T007.
## Implementation Strategy
Грамматики, проверки, интерфейс, запросы, выпуск.
