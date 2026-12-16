
/* JUS-SDK jus_Rtc_WriteStatus2 [behavioral] RTC transfer command 0x46, 1 byte(s), caller buffer:
   write Status2 */

void jus_Rtc_WriteStatus2(undefined4 param_1)

{
  FUN_037fec00(0x8000);
  jus_Rtc_Transfer(6,0x40,param_1,1);
  return;
}

