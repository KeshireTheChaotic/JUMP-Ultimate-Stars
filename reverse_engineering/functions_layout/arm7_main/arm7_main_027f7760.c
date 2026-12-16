
/* JUS-SDK jus_Rtc_WriteTime [behavioral] RTC transfer command 0x66, 3 byte(s), caller buffer: write
   Time */

void jus_Rtc_WriteTime(undefined4 param_1)

{
  FUN_037fec00(0x8000);
  jus_Rtc_Transfer(6,0x60,param_1,3);
  return;
}

