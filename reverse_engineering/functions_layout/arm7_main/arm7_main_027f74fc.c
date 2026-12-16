
/* JUS-SDK jus_Rtc_ReadStatus2 [behavioral] RTC transfer command 0xC6, 1 byte(s), caller buffer:
   read Status2 */

void jus_Rtc_ReadStatus2(undefined4 param_1)

{
  FUN_037fec00(0x8000);
  jus_Rtc_Transfer(0x86,0x40,param_1,1);
  return;
}

