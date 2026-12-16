
/* JUS-SDK jus_Rtc_ReadDateTime [behavioral] RTC transfer command 0xA6, 7 byte(s), caller buffer:
   read DateTime */

void jus_Rtc_ReadDateTime(undefined4 param_1)

{
  FUN_037fec00(0x8000);
  jus_Rtc_Transfer(0x86,0x20,param_1,7);
  return;
}

