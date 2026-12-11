; 划词朗读安装包。默认装到当前用户的 LocalAppData，不进 Program Files，不需要管理员。
; 配置在 %APPDATA%\HuaciLangdu\config.json（Roaming）。安装和卸载都不碰这个目录。
Unicode true

!include "MUI2.nsh"
!include "LogicLib.nsh"

!ifndef STAGE
  !error "请用 makensis /DSTAGE=... /DOUT=... 调用"
!endif
!ifndef OUT
  !error "请指定 /DOUT=安装包输出路径"
!endif
!ifndef VERSION
  !define VERSION "0.2.4"
!endif

Name "划词朗读"
OutFile "${OUT}"
InstallDir "$LOCALAPPDATA\HuaciLangdu"
InstallDirRegKey HKCU "Software\HuaciLangdu" "InstallDir"
RequestExecutionLevel user
ShowInstDetails show
Icon "${__FILEDIR__}\..\src\HuaciLangdu\app.ico"
UninstallIcon "${__FILEDIR__}\..\src\HuaciLangdu\app.ico"

!define MUI_ABORTWARNING
!define MUI_WELCOMEPAGE_TITLE "安装划词朗读 ${VERSION}"
!define MUI_WELCOMEPAGE_TEXT "划词朗读会装到当前用户目录，默认是：$\r$\n$LOCALAPPDATA\HuaciLangdu$\r$\n$\r$\n不需要管理员权限，不会装进 Program Files。$\r$\n$\r$\n设置保存在 %APPDATA%\HuaciLangdu\config.json，安装和升级都不会改动它，停止圆点的位置也会保留。$\r$\n$\r$\n安装前请先在托盘图标上右键 → 退出，关掉正在运行的划词朗读。"
!define MUI_FINISHPAGE_RUN "$INSTDIR\HuaciLangdu.exe"
!define MUI_FINISHPAGE_RUN_TEXT "立即打开划词朗读"

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH

!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES

!insertmacro MUI_LANGUAGE "SimpChinese"

; 程序正在运行时文件被占用，先请用户退出。
!macro CheckRunning un
Function ${un}CheckRunning
  loop_${un}:
    System::Call 'kernel32::OpenMutexW(i 0x00100000, i 0, w "Local\HuaciLangdu_SingleInstance") p .r0'
    ${If} $0 != 0
      System::Call 'kernel32::CloseHandle(p r0)'
      ${If} ${Silent}
        Abort
      ${EndIf}
      MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "划词朗读正在运行。$\r$\n请先在右下角托盘图标上右键 → 退出，然后点「重试」。" IDRETRY loop_${un}
      Abort
    ${EndIf}
FunctionEnd
!macroend
!insertmacro CheckRunning ""
!insertmacro CheckRunning "un."

Function .onInit
  Call CheckRunning
FunctionEnd

Function un.onInit
  Call un.CheckRunning
FunctionEnd

Section "安装"
  SetOutPath "$INSTDIR"
  SetOverwrite on
  File "${STAGE}/HuaciLangdu.exe"
  File "${STAGE}/README.txt"

  WriteUninstaller "$INSTDIR\Uninstall.exe"
  WriteRegStr HKCU "Software\HuaciLangdu" "InstallDir" "$INSTDIR"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\HuaciLangdu" "DisplayName" "划词朗读"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\HuaciLangdu" "UninstallString" "$\"$INSTDIR\Uninstall.exe$\""
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\HuaciLangdu" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\HuaciLangdu" "DisplayIcon" "$INSTDIR\HuaciLangdu.exe"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\HuaciLangdu" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\HuaciLangdu" "Publisher" "TANLANGE"
  WriteRegDWORD HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\HuaciLangdu" "NoModify" 1
  WriteRegDWORD HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\HuaciLangdu" "NoRepair" 1

  ; 开了开机自启的话，把自启指向新装的位置；没开就不动。
  ReadRegStr $0 HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "HuaciLangdu"
  ${If} $0 != ""
    WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "HuaciLangdu" "$\"$INSTDIR\HuaciLangdu.exe$\""
  ${EndIf}

  CreateDirectory "$SMPROGRAMS\划词朗读"
  CreateShortcut "$SMPROGRAMS\划词朗读\划词朗读.lnk" "$INSTDIR\HuaciLangdu.exe"
  CreateShortcut "$SMPROGRAMS\划词朗读\卸载划词朗读.lnk" "$INSTDIR\Uninstall.exe"
  CreateShortcut "$DESKTOP\划词朗读.lnk" "$INSTDIR\HuaciLangdu.exe"
SectionEnd

Section "Uninstall"
  Delete "$INSTDIR\HuaciLangdu.exe"
  Delete "$INSTDIR\README.txt"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  Delete "$SMPROGRAMS\划词朗读\划词朗读.lnk"
  Delete "$SMPROGRAMS\划词朗读\卸载划词朗读.lnk"
  RMDir "$SMPROGRAMS\划词朗读"
  Delete "$DESKTOP\划词朗读.lnk"
  DeleteRegKey HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\HuaciLangdu"
  DeleteRegKey HKCU "Software\HuaciLangdu"
  ; 卸载后不再开机自启。
  DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "HuaciLangdu"
  ; %APPDATA%\HuaciLangdu\config.json 留给用户，不删除。
SectionEnd
