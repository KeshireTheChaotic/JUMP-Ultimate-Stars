
/* WARNING: Globals starting with '_' overlap smaller symbols at the same address */

void FUN_027f6a50(void)

{
  int iVar1;
  undefined1 auStack_28 [4];
  
LAB_027f6b08:
  FUN_037fcbcc(&DAT_027f9854,auStack_28,1);
  switch(DAT_027f9a2c) {
  case 0:
    FUN_027f793c();
    DAT_027f9a28 = 0;
    FUN_027f6f0c(0,0);
    goto LAB_027f6b08;
  case 1:
    FUN_027f783c((_DAT_027ffde8 & 3) >> 1);
    DAT_027f9a28 = 0;
    FUN_027f6f0c(1,0);
    goto LAB_027f6b08;
  case 2:
    break;
  case 3:
    break;
  case 4:
    break;
  case 5:
    break;
  case 6:
    break;
  case 7:
    break;
  case 8:
    break;
  case 9:
    break;
  case 10:
    break;
  case 0xb:
    break;
  case 0xc:
    break;
  case 0xd:
    break;
  case 0xe:
    break;
  case 0xf:
    break;
  case 0x10:
    jus_Rtc_ReadDateTime(&DAT_027ffde8);
    DAT_027f9a28 = 0;
    FUN_027f6f0c(0x10,0);
    goto LAB_027f6b08;
  case 0x11:
    jus_Rtc_ReadDate(&DAT_027ffde8);
    DAT_027f9a28 = 0;
    FUN_027f6f0c(0x11,0);
    goto LAB_027f6b08;
  case 0x12:
    jus_Rtc_ReadTime(0x27ffdec);
    DAT_027f9a28 = 0;
    FUN_027f6f0c(0x12,0);
    goto LAB_027f6b08;
  case 0x13:
    iVar1 = jus_Rtc_TryReadInterruptFrequency(0x27ffdec);
    if (iVar1 == 0) {
      DAT_027f9a28 = 0;
      FUN_027f6f0c(0x13,2);
    }
    else {
      DAT_027f9a28 = 0;
      FUN_027f6f0c(0x13,0);
    }
    goto LAB_027f6b08;
  case 0x14:
    iVar1 = jus_Rtc_TryReadAlarm1(0x27ffdec);
    if (iVar1 == 0) {
      DAT_027f9a28 = 0;
      FUN_027f6f0c(0x14,2);
    }
    else {
      DAT_027f9a28 = 0;
      FUN_027f6f0c(0x14,0);
    }
    goto LAB_027f6b08;
  case 0x15:
    iVar1 = jus_Rtc_TryReadAlarm2(0x27ffdec);
    if (iVar1 == 0) {
      DAT_027f9a28 = 0;
      FUN_027f6f0c(0x15,2);
    }
    else {
      DAT_027f9a28 = 0;
      FUN_027f6f0c(0x15,0);
    }
    goto LAB_027f6b08;
  case 0x16:
    jus_Rtc_ReadStatus1(&DAT_027ffde8);
    DAT_027f9a28 = 0;
    FUN_027f6f0c(0x16,0);
    goto LAB_027f6b08;
  case 0x17:
    jus_Rtc_ReadStatus2(0x27ffdea);
    DAT_027f9a28 = 0;
    FUN_027f6f0c(0x17,0);
    goto LAB_027f6b08;
  case 0x18:
    jus_Rtc_ReadClockAdjust(0x27ffdec);
    DAT_027f9a28 = 0;
    FUN_027f6f0c(0x18,0);
    goto LAB_027f6b08;
  case 0x19:
    jus_Rtc_ReadFree(0x27ffdec);
    DAT_027f9a28 = 0;
    FUN_027f6f0c(0x19,0);
    goto LAB_027f6b08;
  case 0x1a:
    break;
  case 0x1b:
    break;
  case 0x1c:
    break;
  case 0x1d:
    break;
  case 0x1e:
    break;
  case 0x1f:
    break;
  case 0x20:
    jus_Rtc_WriteDateTime(&DAT_027ffde8);
    DAT_027f9a28 = 0;
    FUN_027f6f0c(0x20,0);
    goto LAB_027f6b08;
  case 0x21:
    jus_Rtc_ReadTime(0x27ffdec);
    jus_Rtc_WriteDateTime(&DAT_027ffde8);
    DAT_027f9a28 = 0;
    FUN_027f6f0c(0x21,0);
    goto LAB_027f6b08;
  case 0x22:
    jus_Rtc_WriteTime(0x27ffdec);
    DAT_027f9a28 = 0;
    FUN_027f6f0c(0x22,0);
    goto LAB_027f6b08;
  case 0x23:
    iVar1 = jus_Rtc_TryWriteInterruptFrequency(0x27ffdec);
    if (iVar1 == 0) {
      DAT_027f9a28 = 0;
      FUN_027f6f0c(0x23,2);
    }
    else {
      DAT_027f9a28 = 0;
      FUN_027f6f0c(0x23,0);
    }
    goto LAB_027f6b08;
  case 0x24:
    iVar1 = jus_Rtc_TryWriteAlarm1(0x27ffdec);
    if (iVar1 == 0) {
      DAT_027f9a28 = 0;
      FUN_027f6f0c(0x24,2);
    }
    else {
      DAT_027f9a28 = 0;
      FUN_027f6f0c(0x24,0);
    }
    goto LAB_027f6b08;
  case 0x25:
    iVar1 = jus_Rtc_TryWriteAlarm2(0x27ffdec);
    if (iVar1 == 0) {
      DAT_027f9a28 = 0;
      FUN_027f6f0c(0x25,2);
    }
    else {
      DAT_027f9a28 = 0;
      FUN_027f6f0c(0x25,0);
    }
    goto LAB_027f6b08;
  case 0x26:
    jus_Rtc_WriteStatus1(&DAT_027ffde8);
    DAT_027f9a28 = 0;
    FUN_027f6f0c(0x26,0);
    goto LAB_027f6b08;
  case 0x27:
    jus_Rtc_WriteStatus2(0x27ffdea);
    DAT_027f9a28 = 0;
    FUN_027f6f0c(0x27,0);
    goto LAB_027f6b08;
  case 0x28:
    jus_Rtc_WriteClockAdjust(0x27ffdec);
    DAT_027f9a28 = 0;
    FUN_027f6f0c(0x28,0);
    goto LAB_027f6b08;
  case 0x29:
    goto LAB_027f6ed4;
  }
  DAT_027f9a28 = 0;
  FUN_027f6f0c(DAT_027f9a2c,1);
  goto LAB_027f6b08;
LAB_027f6ed4:
  jus_Rtc_WriteFree(0x27ffdec);
  DAT_027f9a28 = 0;
  FUN_027f6f0c(0x29,0);
  goto LAB_027f6b08;
}

