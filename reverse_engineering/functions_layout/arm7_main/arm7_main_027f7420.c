
/* JUS-SDK jus_Rtc_WriteFree [behavioral] RTC transfer command 0x76, 1 byte(s), caller buffer: write
   Free */

void jus_Rtc_WriteFree(undefined4 param_1)

{
  FUN_037fec00(0x8000);
  jus_Rtc_Transfer(6,0x70,param_1,1);
  return;
}

