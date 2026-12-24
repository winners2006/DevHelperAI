# Задачи 009
## Подготовка и основа
- [X] T001 Зафиксировать контракты в specs/009-project-dialogue/contracts/session.md и проверки SC-001–005 в tests/ProjectChecks.cs и tests/DialogueChecks.cs
- [X] T002 Добавить проверяемую прокрутку и поиск узла в src/ProjectDesktop.cs и src/ProjectWalk.cs
## US1 (P1) Проверка последней страницы
- [X] T003 [US1] Собрать все доступные исходники и ранжировать результаты в src/ProjectSearch.cs и src/ProjectView.cs
## US2 (P1) Проверка отказа и переноса
- [X] T004 [US2] Проверять и последовательно переносить пакет через src/Batch.cs
- [X] T005 [US2] Подготовить предложения ИИ, просмотр и выбор в src/BatchDialog.xaml, src/BatchDialog.xaml.cs и src/Providers.cs
## US3 (P1) Проверка вложенных ветвей
- [X] T006 [US3] Распознать Конфигуратор и собрать метаданные в src/ProjectScreen.cs и src/ProjectSearch.cs
## US4 (P2) Две реплики и остановка
- [X] T007 [P] [US4] Реализовать контекстный запрос и цикл в src/Dialogue.cs и src/VoiceEngine.cs
- [X] T008 [US4] Добавить вкладку и управление сеансом в src/MainWindow.xaml и src/DialogueView.cs
## Завершение
- [X] T009 Обновить README.md и проверить tests/Checks.csproj и src/DeskGuide.csproj
## Порядок и стратегия
Сначала тесты. После T002 независимы US1 и US3, US2 следует за US1. US4 возможна параллельно с US1 после T001. Проверить каждый сценарий отдельно, затем всё приложение.
