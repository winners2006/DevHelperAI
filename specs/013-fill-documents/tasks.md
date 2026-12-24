# Задачи 013
## Этап 1. Подготовка
- [X] T001 Добавить сценарии SC-001–004 в tests/DocumentTests.cs и tests/EnterpriseTests.cs
## Этап 2. Основа
- [X] T002 Распознавать штрихи и координаты слов в src/ProjectScreen.cs и src/DocumentForm.cs
## Этап 3. US1 (P1) Поля и справочники
- [X] T003 [US1] Определять поля и кандидатов в src/DocumentForm.cs
- [X] T004 [US1] Реализовать проверяемый выбор и согласие в src/DocumentFill.cs, src/EnterpriseDesktop.cs
## Этап 4. US2 (P1) Таблица
- [X] T005 [US2] Контролировать строки, количество и цену в src/DocumentForm.cs, src/DocumentFill.cs и src/EnterpriseDesktop.cs
- [X] T006 [P] [US2] Показывать параметры в src/EnterpriseDialog.xaml, src/EnterpriseDialog.xaml.cs и уточнить черновик в src/EnterprisePlan.cs
## Этап 5. US3 (P1) Контроль результата
- [X] T007 [US3] Подключить заполнение и сверку сводки перед записью и проведением в src/EnterpriseRun.cs
## Этап 6. Приёмка
- [X] T008 Описать границы в README.md, проверить tests/Checks.csproj и выпуск src/DeskGuide.csproj
## Зависимости и порядок
После проверок и основы выполнить US1, затем US2, US3 и приёмку. После определения параметров можно параллельно проектировать окно T006. Для US1 проверить отказ выбора, для US2 отсутствие цены, для US3 смену формы после подтверждения.
