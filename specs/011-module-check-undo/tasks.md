# Задачи 011
## Подготовка
- [X] T001 Описать проверки SC-001–004 в tests/ModuleChecksTests.cs и tests/ConfiguratorChecks.cs
## Основа
- [X] T002 Сохранить версии пакетов в src/ModuleHistory.cs и подключить к src/MainWindow.xaml.cs и src/Batch.cs
## US1 (P1) Свежие и старые сообщения
- [X] T003 [US1] Разобрать результаты с адресами в src/ModuleChecks.cs
- [X] T004 [US1] Вызывать контроль модуля в src/ConfiguratorDesktop.cs и src/ProjectScreen.cs, сверять результат в src/Batch.cs
## US2 (P1) Новое согласие и повторная проверка
- [X] T005 [US2] Показать диагностику и готовить исправления в src/BatchDialog.xaml и src/BatchDialog.xaml.cs с использованием src/BatchProposals.cs
## US3 (P1) Откат после перезапуска
- [X] T006 [P] [US3] Реализовать просмотр, удаление и подтверждённое восстановление в src/ModuleHistoryDialog.xaml, src/ModuleHistoryDialog.xaml.cs, src/RdpDialog.xaml и src/RdpDialog.xaml.cs
## Завершение
- [X] T007 Обновить README.md, проверить tests/Checks.csproj и выпуск src/DeskGuide.csproj
## Зависимости
После T001 и T002 выполнять US1, затем US2. US3 можно вести независимо после T002. Общая проверка завершает работу.
