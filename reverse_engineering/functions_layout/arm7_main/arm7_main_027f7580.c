
/* JUS-SDK jus_Rtc_TryWriteAlarm2 [behavioral] RTC command 0x56, 3 byte(s), only if status2 bit 6
   set; returns 0 without transfer otherwise, 1 on transfer */

bool jus_Rtc_TryWriteAlarm2(undefined4 param_1)

{
  bool bVar1;
  ushort local_10 [4];
  
  jus_Rtc_ReadStatus2(local_10);
  bVar1 = (local_10[0] & 0x7f) >> 6 != 0;
  if (bVar1) {
    jus_Rtc_Transfer(6,0x50,param_1,3);
  }
  return bVar1;
}

