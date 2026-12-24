# Решения
- Выбран визуальный обход видимых узлов в разных IDE. Сопоставление по тексту и координатам вместо ввода непроверенных строк поиска. Независимость от файловой системы удалённого компьютера. Варианты [VS Code](https://code.visualstudio.com/docs/editing/editingevolved), [PyCharm](https://www.jetbrains.com/help/pycharm/opening-and-reopening-files-in-the-editor.html), [Visual Studio](https://learn.microsoft.com/visualstudio/ide/navigating-code).
- Визуальная привязка дополняет сверку исходника. Для точки проверяем [WindowFromPoint](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-windowfrompoint) и [GetAncestor](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getancestor). Ограничение — окно RDP не раскрывает полный путь к скрытым файлам.
- Приоритет реализации перед вызовом и тестом, раздельные данные для удалённого источника и локальной правки. Внешняя модель получает только видимые поля при согласии.


- Список SupportedGrammarLanguages в текущем окружении пуст. Для локальных [команд Windows](https://learn.microsoft.com/en-us/uwp/api/windows.media.speechrecognition.speechrecognitionlistconstraint) на других системах использовать только списочную грамматику. Для резервного ввода — локальная модель Whisper. Пользователь явно выбрал системный синтез.
