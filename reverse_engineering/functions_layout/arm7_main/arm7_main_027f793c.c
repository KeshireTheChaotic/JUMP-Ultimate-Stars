
void FUN_027f793c(void)

{
  ushort local_8 [4];
  
  FUN_037fec00(0x8000);
  local_8[0] = local_8[0] & 0xfffe | 1;
  jus_Rtc_Transfer(6,0,local_8,1);
  return;
}

