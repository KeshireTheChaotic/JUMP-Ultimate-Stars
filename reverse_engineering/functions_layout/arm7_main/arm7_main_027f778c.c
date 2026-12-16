
/* JUS-SDK jus_Rtc_ReadTime [behavioral] RTC transfer command 0xE6, 3 byte(s), caller buffer: read
   Time */

void jus_Rtc_ReadTime(undefined4 param_1)

{
  FUN_037fec00(0x8000);
  jus_Rtc_Transfer(0x86,0x60,param_1,3);
  return;
}

