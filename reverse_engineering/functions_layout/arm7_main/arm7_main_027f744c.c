
/* JUS-SDK jus_Rtc_ReadFree [behavioral] RTC transfer command 0xF6, 1 byte(s), caller buffer: read
   Free */

void jus_Rtc_ReadFree(undefined4 param_1)

{
  FUN_037fec00(0x8000);
  jus_Rtc_Transfer(0x86,0x70,param_1,1);
  return;
}

