
/* JUS-SDK jus_Rtc_TryReadInterruptFrequency [behavioral] RTC command 0x96, 1 byte(s), only if
   status2 & 0xB = 1; returns 0 without transfer otherwise, 1 on transfer */

bool jus_Rtc_TryReadInterruptFrequency(undefined4 param_1)

{
  bool bVar1;
  ushort local_10 [4];
  
  jus_Rtc_ReadStatus2(local_10);
  bVar1 = (local_10[0] & 0xb) == 1;
  if (bVar1) {
    jus_Rtc_Transfer(0x86,0x10,param_1,1);
  }
  return bVar1;
}

