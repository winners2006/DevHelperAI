# Задачи 015
## Этап 1. Подготовка
- [X] T001 Зафиксировать SC-001–004 в tests/StockTests.cs, tests/DocumentRetryTests.cs и tests/EnterpriseTests.cs
## Этап 2. Основа
- [X] T002 Выделить полосы и пути страниц в src/DocumentTabs.cs
## Этап 3. US1 (P1) Вложенные страницы
- [X] T003 [US1] Пройти дерево, проверить маршруты и повторные переходы в src/DocumentTabs.cs
## Этап 4. US2 (P1) Остатки
- [X] T004 [P] [US2] Распознавать оба формата и сравнивать потребность в src/StockReport.cs
- [X] T005 [US2] Проверять свежесть отчёта и возврат в src/StockCheck.cs
## Этап 5. US3 (P1) Замена и повтор
- [X] T006 [US3] Ограничить подстановку и проверить цену в src/DocumentForm.cs, src/DocumentFill.cs и src/StockCheck.cs
- [X] T007 [US3] Связать отказ, повтор, согласие и параметры в src/DocumentFailure.cs, src/EnterpriseRun.cs, src/EnterpriseDialog.xaml и src/EnterpriseDialog.xaml.cs
## Этап 6. Приёмка
- [X] T008 Изменить README.md, проверить tests/Checks.csproj и выпуск src/DeskGuide.csproj
## Порядок
После примеров и основы выполнить US1 и US2, затем US3 и приёмку. Расчёт T004 независим от навигации. Для US1 проверить одноимённые ветви, для US2 оба формата и суммирование, для US3 подмену и отказ.
