
/* JUS-SDK jus_Rtc_WriteDateTime [behavioral] RTC transfer command 0x26, 7 byte(s), caller buffer:
   write DateTime */

void jus_Rtc_WriteDateTime(undefined4 param_1)

{
  FUN_037fec00(0x8000);
  jus_Rtc_Transfer(6,0x20,param_1,7);
  return;
}

