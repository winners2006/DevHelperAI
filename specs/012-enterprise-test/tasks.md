# Задачи 012
## Подготовка и основа
- [X] T001 Добавить контрольные случаи SC-001–004 в tests/EnterpriseTests.cs и tests/ConfiguratorChecks.cs
- [X] T002 Хранить полный набор проверок и блокировать неполный перенос в src/Batch.cs и src/EnterpriseRun.cs
## US1 (P1) План по задаче, запрет опасных действий
- [X] T003 [US1] Реализовать ограниченный план, локальную подготовку и запрос модели в src/EnterprisePlan.cs
## US2 (P1) Обновление и запуск только при подтверждении
- [X] T004 [US2] Связать сверку и обновление с запуском клиента в src/EnterpriseRun.cs, src/EnterpriseDesktop.cs и src/ProjectScreen.cs
## US3 (P1) Шаги и согласие на документы
- [X] T005 [US3] Сверять результаты и подтверждать действия в src/EnterpriseDesktop.cs и src/EnterpriseRun.cs
- [X] T006 [P] [US3] Добавить просмотр плана и отчёта в src/EnterpriseDialog.xaml и src/EnterpriseDialog.xaml.cs
## US4 (P1) Диагностика и предложения
- [X] T007 [US4] Подключить предложения для подтверждённых ошибок и вход в тест в src/BatchDialog.xaml и src/BatchDialog.xaml.cs
## Завершение
- [X] T008 Обновить README.md, проверить tests/Checks.csproj и выпуск src/DeskGuide.csproj
## Порядок
После тестовых примеров и основы выполнить US1 и US2. Интерфейс US3 возможен параллельно с реализацией шагов после согласования контракта плана. Затем US4 и приёмка.
