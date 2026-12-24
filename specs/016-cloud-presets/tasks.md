# Задачи 016
## Подготовка и основа
- [X] T001 Сверить API и совместимость в research.md и contracts/providers.md.
- [X] T002 Реализовать справочник в src/CloudProviders.cs и значения по умолчанию в src/Core.cs.
## Выбор и отправка
- [X] T003 [US1] Добавить список и подстановку в src/MainWindow.xaml и src/MainWindow.xaml.cs. Проверка SC-001.
- [X] T004 [US2] Очищать облачный ключ в src/MainWindow.xaml.cs и проверить маршруты и отказ в tests/CloudChecks.cs. Проверка SC-002.
## Восстановление
- [X] T005 [US3] Обработать ручной адрес и восстановление в src/MainWindow.xaml.cs, проверить через tests/Program.cs и tests/CloudChecks.cs. Проверка SC-003.
## Приёмка
- [X] T006 Обновить README.md, собрать src, выполнить tests и проверить окно по quickstart.md.

## Порядок
T001 → T002 → T003 → T004 и T005 → T006. Первое полезное действие даёт T003. Проверку HTTP и восстановление можно проверять независимо.
