
/* JUS-SDK jus_Rtc_WriteStatus1 [behavioral] RTC transfer command 0x06, 1 byte(s), caller buffer:
   write Status1 */

void jus_Rtc_WriteStatus1(undefined4 param_1)

{
  FUN_037fec00(0x8000);
  jus_Rtc_Transfer(6,0,param_1,1);
  return;
}

