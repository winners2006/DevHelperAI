# Tasks: DeskGuide
## Phase 1: Setup
- [x] T001 Настроить WPF и проверки в src/DeskGuide.csproj, tests/Checks.csproj и .gitignore.
## Phase 2: Foundational
- [x] T002 Описать профиль, хранение настроек и черновики в src/Core.cs (FR-02,06).
## Phase 3: User Story 1 — Окно (P1)
Проверка — три примера SC-01.
- [x] T003 [P] [US1] Реализовать горячую клавишу и OCR в src/Capture.cs (FR-01,07).
- [x] T004 [P] [US1] Выбирать действие и объяснение в src/Core.cs (FR-02).
- [x] T005 [US1] Отобразить источник и результат, организовать копирование в src/MainWindow.xaml и src/MainWindow.xaml.cs (FR-01,03).
## Phase 4: User Story 2 — Провайдеры (P1)
Проверка — смена адреса и отказ SC-02.
- [x] T006 [US2] Реализовать два протокола и проверку данных в src/Providers.cs (FR-04,05,07).
- [x] T007 [US2] Настроить подключения, согласие и отмену в src/MainWindow.xaml.cs и src/MainWindow.xaml (FR-04,05,07).
## Phase 5: User Story 3 — Профиль (P2)
Проверка — перезапуск и сброс SC-03.
- [x] T008 [US3] Реализовать редактор и применение профиля в src/MainWindow.xaml.cs и src/MainWindow.xaml (FR-06).
## Phase 6: Polish
- [x] T009 Выполнить проверки tests/Program.cs и замер SC-04, описать запуск в README.md.
## Dependencies & Execution Order
T001 → T002 → US1 → US2 → US3 → T009. В US1 можно параллельно выполнить T003 и T004.
## Implementation Strategy
Сначала местный черновик, затем ИИ и настройка под пользователя. Контроль после сборки.
