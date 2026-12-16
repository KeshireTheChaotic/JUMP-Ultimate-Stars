
/* JUS-SDK jus_Rtc_ReadClockAdjust [behavioral] RTC transfer command 0xB6, 1 byte(s), caller buffer:
   read ClockAdjust */

void jus_Rtc_ReadClockAdjust(undefined4 param_1)

{
  FUN_037fec00(0x8000);
  jus_Rtc_Transfer(0x86,0x30,param_1,1);
  return;
}

