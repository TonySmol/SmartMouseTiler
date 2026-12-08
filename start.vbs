Option Explicit
' SmartMouseTiler launcher (WSH) with smart UAC elevation.

Dim shell, app, files, folder, exe, target, command, code, isAdmin, canElevate
Set shell = CreateObject("WScript.Shell")
Set app = CreateObject("Shell.Application")
Set files = CreateObject("Scripting.FileSystemObject")

' 1. Проверяем, запущен ли скрипт УЖЕ от имени администратора
isAdmin = (shell.Run("cmd /c net session >nul 2>&1", 0, True) = 0)

' 2. Если еще не админ — проверяем, есть ли у учетки вообще права админа (S-1-5-32-544)
If Not isAdmin Then
    canElevate = (shell.Run("cmd /c whoami /groups | find ""S-1-5-32-544"" >nul 2>&1", 0, True) = 0)
    If canElevate Then
        ' Дома (права есть): перезапускаем этот же VBS с запросом UAC
        app.ShellExecute "wscript.exe", """" & WScript.ScriptFullName & """", "", "runas", 1
        WScript.Quit
    End If
End If

' 3. Дальше идет твоя штатная логика запуска (дома пойдет с правами админа, на работе — как обычный юзер)
folder = files.GetParentFolderName(WScript.ScriptFullName)
exe = files.BuildPath(folder, "SmartMouseTiler.exe")

If files.FileExists(exe) Then
    shell.Environment("PROCESS")("SMT_HOME") = folder
    shell.CurrentDirectory = folder
    code = shell.Run("""" & exe & """", 0, False)
    If code = -2147024894 Or code = 5 Then
        target = files.BuildPath(folder, "script.ps1")
        If files.FileExists(target) Then
            command = "powershell.exe -STA -WindowStyle Hidden -NoProfile -ExecutionPolicy Bypass -File """ & target & """"
            shell.Run command, 0, False
        Else
            MsgBox "SmartMouseTiler.exe is blocked by policy and script.ps1 was not found:" & vbCrLf & folder, 16, "SmartMouseTiler"
            WScript.Quit 1
        End If
    ElseIf code <> 0 Then
        MsgBox "SmartMouseTiler.exe failed to start (code " & code & ")." & vbCrLf & "The file is damaged or blocked by policy." & vbCrLf & "You can delete or rename the EXE - the launcher will fall back to script.ps1.", 48, "SmartMouseTiler"
    End If
Else
    target = files.BuildPath(folder, "script.ps1")
    If Not files.FileExists(target) Then
        MsgBox "SmartMouseTiler.exe / script.ps1 not found: " & folder, 16, "SmartMouseTiler"
        WScript.Quit 1
    End If
    shell.Environment("PROCESS")("SMT_HOME") = folder
    shell.CurrentDirectory = folder
    command = "powershell.exe -STA -WindowStyle Hidden -NoProfile -ExecutionPolicy Bypass -File """ & target & """"
    shell.Run command, 0, False
End If
