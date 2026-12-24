# Tasks: Проект RDP
## Phase 1: Setup
- [X] T001 Добавить tests/ProjectChecks.cs и вызов в tests/Program.cs.
## Phase 2: Foundational
- [X] T002 Получать координаты слов через src/Capture.cs и src/ProjectScreen.cs (FR-01).
## Phase 3: User Story 1
- [X] T003 [US1] Выделить дерево в src/ProjectScreen.cs, ограничить переходы в src/RdpDesktop.cs и src/ProjectDesktop.cs (FR-01,02).
## Phase 4: User Story 2
- [X] T004 [US2] Найти реализацию, связи и строку в src/ProjectSearch.cs, проверять неоднозначность и актуальность (FR-02,03).
## Phase 5: User Story 3
- [X] T005 [US3] Добавить запуск по задаче, передачу контекста и защиту черновика в src/RdpDialog.xaml, src/RdpDialog.xaml.cs, src/MainWindow.xaml.cs и src/CodeEditor.cs (FR-04,05).
- [X] T006 [US3] Проверить имя открытого документа перед действиями в src/RemoteEditor.cs (FR-04).
## Phase 6: User Story 4
- [X] T008 [US4] Добавить tests/VoiceChecks.cs, зависимости src/DeskGuide.csproj и локальный движок src/VoiceEngine.cs (FR-06).
- [X] T009 [US4] Подключить голосовые команды и ответы в src/MainWindow.xaml, src/VoiceView.cs, src/CodeEditor.cs и src/MainWindow.xaml.cs (FR-06).
## Phase 7: Polish
- [X] T007 Обновить README.md, проверить tests/Checks.csproj, выпуск.
## Dependencies & Execution Order
Тесты → снимок → дерево → поиск → интерфейс и сверка → проверка.
## Implementation Strategy
Тестовые окна, имитация навигации, контроль отказа и предыдущих сценариев.
