; 划词朗读安装包。默认装到当前用户的 LocalAppData，不进 Program Files，不需要管理员。
; 配置在 %APPDATA%\HuaciLangdu\config.json（Roaming）。安装和卸载都不碰这个目录。
; 程序正在运行时：先请它正常退出（WM_QUIT），等不到再强制结束；安装完成后自动启动新程序。
Unicode true

!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "FileFunc.nsh"

!ifndef STAGE
  !error "请用 makensis /DSTAGE=... /DOUT=... 调用"
!endif
!ifndef OUT
  !error "请指定 /DOUT=安装包输出路径"
!endif
!ifndef VERSION
  !define VERSION "0.2.5"
!endif

Name "划词朗读"
OutFile "${OUT}"
InstallDir "$LOCALAPPDATA\HuaciLangdu"
InstallDirRegKey HKCU "Software\HuaciLangdu" "InstallDir"
RequestExecutionLevel user
ShowInstDetails show
Icon "../src/HuaciLangdu/app.ico"
UninstallIcon "../src/HuaciLangdu/app.ico"

!define MUI_ABORTWARNING
!define MUI_WELCOMEPAGE_TITLE "安装划词朗读 ${VERSION}"
!define MUI_WELCOMEPAGE_TEXT "划词朗读会装到当前用户目录，默认是：$\r$\n$LOCALAPPDATA\HuaciLangdu$\r$\n$\r$\n不需要管理员权限，不会装进 Program Files。$\r$\n$\r$\n设置保存在 %APPDATA%\HuaciLangdu\config.json，安装和升级都不会改动它，停止圆点的位置也会保留。$\r$\n$\r$\n如果划词朗读正在运行，安装程序会自动关闭它，安装完成后再自动打开新版本，不需要先手动退出。"

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH

!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES

!insertmacro MUI_LANGUAGE "SimpChinese"

Var CloseTargetPid
Var CloseFoundPid
Var CloseFoundPath
Var CloseResult

; 关闭所有正在运行的划词朗读。
; $CloseResult：0 = 本来就没在运行；1 = 已关闭；2 = 关不掉。
!macro CloseRunning un
; ---------- 判断一个进程是不是划词朗读 ----------
; 入栈：进程 exe 的完整路径。出栈：1 = 是，0 = 不是。
; 进程名必须是 HuaciLangdu.exe，并且文件的版本信息里产品名是「划词朗读」，避免误关同名的别的程序。
Function ${un}IsHuaciExe
  Exch $0
  Push $1
  Push $2
  Push $3
  Push $4
  Push $5
  Push $6
  Push $7
  StrCpy $7 0

  ${GetFileName} "$0" $1
  ${If} $1 != "HuaciLangdu.exe"
    Goto ${un}ishuaci_done
  ${EndIf}

  System::Call 'version::GetFileVersionInfoSizeW(w r0, *i .r1) i .r2'
  ${If} $2 == 0
    Goto ${un}ishuaci_done
  ${EndIf}
  System::Alloc $2
  Pop $3
  ${If} $3 == 0
    Goto ${un}ishuaci_done
  ${EndIf}
  System::Call 'version::GetFileVersionInfoW(w r0, i 0, i r2, p r3) i .r4'
  ${If} $4 != 0
    System::Call 'version::VerQueryValueW(p r3, w "\VarFileInfo\Translation", *p .r5, *i .r6) i .r4'
    ${If} $4 != 0
    ${AndIf} $6 >= 4
      System::Call '*$5(&i2 .r1, &i2 .r2)'
      IntFmt $1 "%04x" $1
      IntFmt $2 "%04x" $2
      System::Call 'version::VerQueryValueW(p r3, w "\StringFileInfo\$1$2\ProductName", *p .r5, *i .r6) i .r4'
      ${If} $4 != 0
      ${AndIf} $6 > 0
        System::Call '*$5(&w${NSIS_MAX_STRLEN} .r1)'
        ${If} $1 == "划词朗读"
          StrCpy $7 1
        ${EndIf}
      ${EndIf}
    ${EndIf}
  ${EndIf}
  System::Free $3

  ${un}ishuaci_done:
  StrCpy $0 $7
  Pop $7
  Pop $6
  Pop $5
  Pop $4
  Pop $3
  Pop $2
  Pop $1
  Exch $0
FunctionEnd

; 入栈：PID。出栈：1 = 这个进程是划词朗读（同时把路径放进 $CloseFoundPath）。
Function ${un}IsHuaciPid
  Exch $0
  Push $1
  Push $2
  Push $3
  Push $4
  StrCpy $4 0
  System::Call 'kernel32::OpenProcess(i 0x1000, i 0, i r0) p .r1'
  ${If} $1 != 0
    StrCpy $2 ${NSIS_MAX_STRLEN}
    System::Call 'kernel32::QueryFullProcessImageNameW(p r1, i 0, w .r3, *i r2) i .r2'
    System::Call 'kernel32::CloseHandle(p r1)'
    ${If} $2 != 0
      Push $3
      Call ${un}IsHuaciExe
      Pop $4
      ${If} $4 == 1
        StrCpy $CloseFoundPath $3
      ${EndIf}
    ${EndIf}
  ${EndIf}
  StrCpy $0 $4
  Pop $4
  Pop $3
  Pop $2
  Pop $1
  Exch $0
FunctionEnd

; 找出一个正在运行的划词朗读进程。结果：$CloseFoundPid（0 = 没有）。
Function ${un}FindHuaciProcess
  Push $0
  Push $1
  Push $2
  Push $3
  Push $4
  StrCpy $CloseFoundPid 0
  System::Call 'kernel32::CreateToolhelp32Snapshot(i 2, i 0) p .r0'
  ${If} $0 == -1
    Goto ${un}find_done
  ${EndIf}
  ; PROCESSENTRY32W（32 位安装程序）：dwSize 在 0，th32ProcessID 在 8，szExeFile 在 36，总长 556。
  System::Alloc 556
  Pop $1
  System::Call '*$1(i 556)'
  System::Call 'kernel32::Process32FirstW(p r0, p r1) i .r2'
  ${DoWhile} $2 != 0
    System::Call '*$1(i, i, i .r3, i, i, i, i, i, i, &w260 .r4)'
    ${If} $4 == "HuaciLangdu.exe"
      Push $3
      Call ${un}IsHuaciPid
      Pop $4
      ${If} $4 == 1
        StrCpy $CloseFoundPid $3
        ${Break}
      ${EndIf}
    ${EndIf}
    System::Call 'kernel32::Process32NextW(p r0, p r1) i .r2'
  ${Loop}
  System::Free $1
  System::Call 'kernel32::CloseHandle(p r0)'
  ${un}find_done:
  Pop $4
  Pop $3
  Pop $2
  Pop $1
  Pop $0
FunctionEnd

; 给 $CloseTargetPid 的每个线程发 WM_QUIT。界面线程收到后会像托盘菜单「退出」一样正常收尾退出。
Function ${un}PostQuitToTarget
  Push $0
  Push $1
  Push $2
  Push $3
  Push $4
  System::Call 'kernel32::CreateToolhelp32Snapshot(i 4, i 0) p .r0'
  ${If} $0 == -1
    Goto ${un}quit_done
  ${EndIf}
  ; THREADENTRY32：dwSize 0，th32ThreadID 8，th32OwnerProcessID 12，总长 28。
  System::Alloc 28
  Pop $1
  System::Call '*$1(i 28)'
  System::Call 'kernel32::Thread32First(p r0, p r1) i .r2'
  ${DoWhile} $2 != 0
    System::Call '*$1(i, i, i .r3, i .r4)'
    ${If} $4 == $CloseTargetPid
      System::Call 'user32::PostThreadMessageW(i r3, i 0x0012, p 0, p 0)'
    ${EndIf}
    System::Call 'kernel32::Thread32Next(p r0, p r1) i .r2'
  ${Loop}
  System::Free $1
  System::Call 'kernel32::CloseHandle(p r0)'
  ${un}quit_done:
  Pop $4
  Pop $3
  Pop $2
  Pop $1
  Pop $0
FunctionEnd

; 等单实例互斥量 Local\HuaciLangdu_SingleInstance 消失，最多约 5 秒。
Function ${un}WaitMutexGone
  Push $0
  Push $1
  StrCpy $1 0
  ${Do}
    System::Call 'kernel32::OpenMutexW(i 0x00100000, i 0, w "Local\HuaciLangdu_SingleInstance") p .r0'
    ${If} $0 == 0
      ${Break}
    ${EndIf}
    System::Call 'kernel32::CloseHandle(p r0)'
    IntOp $1 $1 + 1
    ${If} $1 >= 25
      ${Break}
    ${EndIf}
    Sleep 200
  ${Loop}
  Pop $1
  Pop $0
FunctionEnd

Function ${un}CloseRunning
  Push $0
  Push $1
  Push $2
  Push $3
  StrCpy $CloseResult 0
  StrCpy $3 0
  ${Do}
    Call ${un}FindHuaciProcess
    ${If} $CloseFoundPid == 0
      ${Break}
    ${EndIf}
    StrCpy $CloseResult 1
    IntOp $3 $3 + 1
    ${If} $3 > 10
      StrCpy $CloseResult 2
      ${Break}
    ${EndIf}
    StrCpy $CloseTargetPid $CloseFoundPid
    DetailPrint "划词朗读正在运行（PID $CloseTargetPid），正在请它退出…"

    ; SYNCHRONIZE | PROCESS_TERMINATE | PROCESS_QUERY_LIMITED_INFORMATION
    System::Call 'kernel32::OpenProcess(i 0x00101001, i 0, i $CloseTargetPid) p .r0'
    ${If} $0 == 0
      StrCpy $CloseResult 2
      ${Break}
    ${EndIf}

    Call ${un}PostQuitToTarget
    System::Call 'kernel32::WaitForSingleObject(p r0, i 6000) i .r1'
    ${If} $1 != 0
      DetailPrint "划词朗读没有在几秒内退出，改为强制结束。"
      System::Call 'kernel32::TerminateProcess(p r0, i 0) i .r2'
      System::Call 'kernel32::WaitForSingleObject(p r0, i 5000) i .r1'
    ${EndIf}
    System::Call 'kernel32::CloseHandle(p r0)'
    ${If} $1 != 0
      StrCpy $CloseResult 2
      ${Break}
    ${EndIf}
  ${Loop}

  ${If} $CloseResult == 1
    Call ${un}WaitMutexGone
    ; 等文件不再被占用。
    StrCpy $1 0
    ${DoWhile} $1 < 25
      ${IfNot} ${FileExists} "$INSTDIR\HuaciLangdu.exe"
        ${Break}
      ${EndIf}
      ClearErrors
      FileOpen $2 "$INSTDIR\HuaciLangdu.exe" a
      ${IfNot} ${Errors}
        FileClose $2
        ${Break}
      ${EndIf}
      IntOp $1 $1 + 1
      Sleep 200
    ${Loop}
  ${EndIf}

  Pop $3
  Pop $2
  Pop $1
  Pop $0
FunctionEnd
!macroend
!insertmacro CloseRunning ""
!insertmacro CloseRunning "un."

Section "安装"
  Call CloseRunning
  ${If} $CloseResult == 2
    DetailPrint "无法关闭正在运行的划词朗读，安装停止。"
    ${IfNot} ${Silent}
      MessageBox MB_OK|MB_ICONSTOP "安装程序没能关闭正在运行的划词朗读，安装已停止。$\r$\n可以在右下角托盘图标上右键 → 退出，然后重新运行安装包。"
    ${EndIf}
    SetErrorLevel 2
    Abort
  ${EndIf}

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

  ; 安装完成后自动启动新程序。普通安装和静默安装（/S）都会启动。
  DetailPrint "正在启动划词朗读…"
  SetOutPath "$INSTDIR"
  Exec '"$INSTDIR\HuaciLangdu.exe"'
SectionEnd

Section "Uninstall"
  Call un.CloseRunning
  ${If} $CloseResult == 2
    DetailPrint "无法关闭正在运行的划词朗读，卸载停止。"
    ${IfNot} ${Silent}
      MessageBox MB_OK|MB_ICONSTOP "卸载程序没能关闭正在运行的划词朗读，卸载已停止。$\r$\n可以在右下角托盘图标上右键 → 退出，然后重新卸载。"
    ${EndIf}
    SetErrorLevel 2
    Abort
  ${EndIf}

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
  ; 卸载后不启动程序。
SectionEnd
