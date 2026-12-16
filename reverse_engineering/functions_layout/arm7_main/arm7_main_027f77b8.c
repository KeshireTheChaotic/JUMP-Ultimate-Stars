
/* JUS-SDK jus_Rtc_ReadDate [behavioral] RTC date/time command 0xA6, reads only the first 4 bytes
   (year/month/day/weekday) */

void jus_Rtc_ReadDate(undefined4 param_1)

{
  FUN_037fec00(0x8000);
  jus_Rtc_Transfer(0x86,0x20,param_1,4);
  return;
}

