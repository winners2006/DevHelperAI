# Задачи 017
## Подготовка
- [X] T001 Зафиксировать наблюдения и ограничения в research.md и contracts/session.md.
- [X] T002 Создать модель сеанса и обнаружение в src/RdpSessions.cs и src/RdpDesktop.cs.
## Вкладки и окна
- [X] T003 [US1] Распознавать активную вкладку и исключать скрытые в src/RdpSessions.cs. SC-001.
- [X] T004 [US2] Поддержать окна и автоматический выбор при возврате в src/RdpDialog.xaml и src/RdpDialog.xaml.cs. SC-001.
## Удержание цели
- [X] T005 [US3] Привязать ввод и распознавание в src/RdpDesktop.cs, ProjectDesktop.cs, ProjectView.cs, ConfiguratorDesktop.cs и EnterpriseDesktop.cs, а также наблюдение и горячие клавиши в MainWindow.xaml.cs, WatchSession.cs и WatchView.cs. Разделить откат по сеансам в src/Batch.cs и src/ModuleHistoryDialog.xaml.cs. SC-002.
## Проверки
- [X] T006 Проверить выбор, ввод и смену сессии в tests/RdmChecks.cs и tests/RemoteChecks.cs. SC-001 и SC-002.
- [X] T007 Обновить README.md, собрать, выполнить тесты и проверить обнаружение в установленном RDM по quickstart.md. SC-003.

## Порядок
После T001 и T002 идут T003, T004 и T005. Тестовые примеры T006 независимы от оформления диалога. Завершает T007.
