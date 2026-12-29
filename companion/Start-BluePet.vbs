Option Explicit

Dim sh, dir, command
Set sh = CreateObject("WScript.Shell")
dir = CreateObject("Scripting.FileSystemObject").GetParentFolderName(WScript.ScriptFullName)
sh.Environment("Process")("PEDEX_DATA_DIR") = dir & "\data"
command = """" & dir & "\BluePet.exe"""
If WScript.Arguments.Count > 0 Then
    If WScript.Arguments(0) = "--hidden" Then command = command & " --hidden"
End If
sh.Run command, 1, False
