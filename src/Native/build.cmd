@echo off
setlocal
set "DG_SRC=%~dp0"
set "CORE=tree-sitter-0.25.2\tree_sitter\core\lib"
set "OPTS=/nologo /c /bigobj /MT /std:c11 /utf-8 /DNDEBUG /D_CRT_SECURE_NO_WARNINGS"
cl.exe %OPTS% /O2 /I "%CORE%\include" /I "%CORE%\src" "%CORE%\src\lib.c" "%DG_SRC%check.c" || exit /b 1
call :grammar bsl tree_sitter_bsl-0.1.6\src || exit /b 1
call :grammar python tree_sitter_python-0.25.0\src || exit /b 1
call :grammar dart tree_sitter_dart-0.1.0\src || exit /b 1
call :grammar javascript tree_sitter_javascript-0.25.0\src || exit /b 1
call :grammar typescript tree_sitter_typescript-0.23.2\typescript\src || exit /b 1
call :grammar c_sharp tree_sitter_c_sharp-0.25.0\src || exit /b 1
link.exe /nologo /DLL /OUT:"%DG_SRC%DeskGuideSyntax.dll" /IMPLIB:bridge.lib check.obj lib.obj g_bsl.obj g_python.obj s_python.obj g_dart.obj s_dart.obj g_javascript.obj s_javascript.obj g_typescript.obj s_typescript.obj g_c_sharp.obj s_c_sharp.obj
exit /b %errorlevel%
:grammar
cl.exe %OPTS% /Od /I "%2" /Fog_%1.obj "%2\parser.c" || exit /b 1
if not exist "%2\scanner.c" exit /b 0
cl.exe %OPTS% /O2 /I "%2" /Fos_%1.obj "%2\scanner.c"
exit /b %errorlevel%
