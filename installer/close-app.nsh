; Closes a running app before its files are replaced or deleted. Asks first; a silent run cannot ask,
; so it aborts with exit code 2. The app gets the chance to exit by itself, then it is ended by force.
; The including script defines APP_EXE, APP_MUTEX, APP_EXIT_EVENT and the LangStrings AppRunning and AppCloseFailed.

; Waits up to TRIES x 200 ms for the app to release its mutex. Leaves 0 in $0 once it is gone.
!macro WaitForMutexGone TRIES
  StrCpy $1 0
  ${Do}
    System::Call 'kernel32::OpenMutexW(i 0x100000, i 0, w "${APP_MUTEX}") p .r0'
    ${If} $0 P= 0
      ${ExitDo}
    ${EndIf}
    System::Call 'kernel32::CloseHandle(p r0)'
    StrCpy $0 1
    Sleep 200
    IntOp $1 $1 + 1
  ${LoopUntil} $1 >= ${TRIES}
!macroend

!macro CloseRunningApp un
Function ${un}CloseRunningApp
  !insertmacro WaitForMutexGone 1
  StrCmp $0 0 done

  MessageBox MB_OKCANCEL|MB_ICONEXCLAMATION "$(AppRunning)" /SD IDCANCEL IDOK close
  SetErrorLevel 2
  Abort

  close:
  ; Ask the app to exit. Versions without this event go straight to the forced end.
  System::Call 'kernel32::OpenEventW(i 0x2, i 0, w "${APP_EXIT_EVENT}") p .r0'
  StrCmp $0 0 force
  System::Call 'kernel32::SetEvent(p r0)'
  System::Call 'kernel32::CloseHandle(p r0)'
  !insertmacro WaitForMutexGone 50
  StrCmp $0 0 closed

  force:
  nsExec::Exec '"$SYSDIR\taskkill.exe" /F /IM "${APP_EXE}"'
  Pop $0
  !insertmacro WaitForMutexGone 25
  StrCmp $0 0 closed
  MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "$(AppCloseFailed)" IDRETRY close
  SetErrorLevel 2
  Abort

  closed:
  ; The mutex goes a moment before the process does; give Windows time to unlock the files.
  Sleep 1000
  done:
FunctionEnd
!macroend
