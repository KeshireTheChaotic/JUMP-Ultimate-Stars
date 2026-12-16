
/* JUS-SDK jus_Rtc_WriteClockAdjust [behavioral] RTC transfer command 0x36, 1 byte(s), caller
   buffer: write ClockAdjust */

void jus_Rtc_WriteClockAdjust(undefined4 param_1)

{
  FUN_037fec00(0x8000);
  jus_Rtc_Transfer(6,0x30,param_1,1);
  return;
}

