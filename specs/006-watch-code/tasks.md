# Tasks: Наблюдение
## Phase 1: Setup
- [X] T001 Подготовить тесты FR-01–06 в tests/WatchChecks.cs и tests/Program.cs.
## Phase 2: Foundational
- [X] T002 Разработать механизм отмены сеанса и защиты выбранного окна в src/Capture.cs и src/WatchSession.cs.
## Phase 3: User Story 1
- [X] T003 [US1] Реализовать хранение и сброс задачи в src/WatchMemory.cs и src/MainWindow.xaml.cs. Проверить восстановление (FR-01).
## Phase 4: User Story 2
- [X] T004 [US2] Реализовать анализ видимого кода и сохранение контекста в src/WatchAnalysis.cs. Проверить переход к диагностике (FR-03).
- [X] T005 [US2] Встроить управление наблюдением в src/MainWindow.xaml, src/MainWindow.xaml.cs и src/WatchView.cs. Проверить фокус и остановку (FR-02,06).
## Phase 5: User Story 3
- [X] T006 [US3] Реализовать локальную диагностику, историю и связь с предложениями в src/WatchAnalysis.cs и src/CodeEditor.cs. Проверить шесть языков и состав запроса (FR-04,05).
## Phase 6: Polish
- [X] T007 Обновить README.md, проверить tests/Checks.csproj, запуск и выпуск.
## Dependencies & Execution Order
Тесты → сеанс → память → анализ → интерфейс → диагностика → проверка.
## Implementation Strategy
Сначала проверка границ сеанса. Затем работа всей вкладки с локальным тестовым окном и тестовым сервером.
