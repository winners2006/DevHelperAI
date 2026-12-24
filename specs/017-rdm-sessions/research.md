# Исследование
В локальном RDM 2026.2.19.0 обнаружено несколько верхних окон. Среди них есть окно с одним видимым UIContainerClass. В нём отдельные IHWindowClass_mstscax и OPWindowClass_mstscax с одинаковыми границами. Это наблюдение для установленной версии. Выбор только по заголовку либо MainWindowHandle не различает вкладки и отсоединённые окна.

Перечисляем дочерние окна, сверяем их корень, границы и фокус. Документация Microsoft описывает [перечисление](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-enumchildwindows), [проверку корня](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getancestor) и [фокус потока](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getguithreadinfo). Видимость сама по себе не исключает перекрытия. [IsWindowVisible](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-iswindowvisible)

По итогам анализа путей приложения активация остаётся за верхним окном. Для распознавания и расчёта координат берём область изображения, фокус и попадание сверяем с вводом. Прежние копии и откаты различаем по конкретному подключению. При смене цели во время действия прерываем его.
