
/* JUS-SDK jus_Rtc_ReadStatus1 [behavioral] RTC transfer command 0x86, 1 byte(s), caller buffer:
   read Status1 */

void jus_Rtc_ReadStatus1(undefined4 param_1)

{
  FUN_037fec00(0x8000);
  jus_Rtc_Transfer(0x86,0,param_1,1);
  return;
}

