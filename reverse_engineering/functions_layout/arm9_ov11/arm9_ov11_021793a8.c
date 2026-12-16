
/* WARNING: Removing unreachable block (ram,0x021793f0) */

int FUN_021793a8(int param_1,int *param_2)

{
  int iVar1;
  char cVar2;
  bool bVar3;
  undefined *puVar4;
  char cVar5;
  char cVar6;
  int iVar7;
  int iVar8;
  int iVar9;
  int iVar10;
  uint uVar11;
  int iVar12;
  uint uVar13;
  uint uVar14;
  bool bVar15;
  bool bVar16;
  
  (**(code **)(*param_2 + 0x10))();
  if (*(char *)(*(int *)PTR_DAT_02179634 + 0x414) == '\0') {
    iVar7 = FUN_0201a418(*(int *)PTR_DAT_02179634,0,0x51);
  }
  else {
    iVar7 = FUN_0201a6d8(*(undefined4 *)PTR_DAT_02179638,0x51);
  }
  thunk_FUN_02002488(iVar7,0xff,0x51);
  iVar8 = (**(code **)(*(int *)param_2[1] + 0x2c))((int *)param_2[1],0);
  iVar9 = 0;
  do {
    puVar4 = PTR_DAT_02179640;
    if ((*(byte *)(iVar8 + 0x2e) <= *(byte *)(param_1 + 0x2e)) &&
       ((uVar11 = (uint)*(char *)(iVar8 + 0x2f), (int)uVar11 < 0 ||
        ((*(uint *)(PTR_DAT_0217963c + (uVar11 >> 5) * 4 + 0xa14) & 1 << (uVar11 & 0x1f)) != 0)))) {
      bVar3 = true;
      for (uVar11 = 0; (int)uVar11 < 0x28; uVar11 = uVar11 + 1) {
        if ((*(uint *)(iVar8 + ((int)uVar11 >> 5) * 4) &
            1 << (uVar11 + ((int)uVar11 >> 5) * -0x20 & 0xff)) != 0) {
          if ((int)uVar11 < 4) {
            if ((uVar11 & 1) != 0) goto LAB_02179570;
            uVar13 = (uint)*(ushort *)(iVar8 + (uVar11 & 0xfffffffe) + 8);
            uVar14 = (uint)*(ushort *)(param_1 + (uVar11 & 0xfffffffe) + 8);
          }
          else {
            uVar13 = (uint)*(byte *)(iVar8 + uVar11 + 8);
            uVar14 = (uint)*(byte *)(param_1 + uVar11 + 8);
          }
          bVar16 = true;
          if (0 < (int)*(uint *)(puVar4 + uVar11 * 4)) {
            uVar13 = *(uint *)(puVar4 + uVar11 * 4);
          }
          if (uVar11 - 0xc < 3) {
            for (iVar10 = 0; iVar12 = (int)(char)PTR_DAT_02179644[iVar10], -1 < iVar12;
                iVar10 = iVar10 + 1) {
              bVar15 = SBORROW4(iVar12,iVar9);
              iVar1 = iVar12 - iVar9;
              if (iVar12 <= iVar9) {
                iVar12 = iVar12 + 3;
                bVar15 = SBORROW4(iVar9,iVar12);
                iVar1 = iVar9 - iVar12;
              }
              if (iVar12 == iVar9 || iVar1 < 0 != bVar15) {
                uVar13 = 0x60;
                bVar16 = false;
                break;
              }
            }
          }
          if (((uVar11 == 5 || uVar11 == 8) && (0xc < iVar9)) && (iVar9 < 0x11)) {
            bVar16 = false;
          }
          if (bVar16) {
            bVar16 = SBORROW4(uVar14,uVar13);
            iVar10 = uVar14 - uVar13;
          }
          else {
            bVar16 = SBORROW4(uVar13,uVar14);
            iVar10 = uVar13 - uVar14;
          }
          if (iVar10 < 0 != bVar16) {
            bVar3 = false;
            break;
          }
          *(char *)(iVar7 + iVar9) = *(char *)(iVar7 + iVar9) + '\x01';
        }
LAB_02179570:
      }
      if (!bVar3) {
        *(undefined1 *)(iVar7 + iVar9) = 0xff;
      }
    }
    iVar9 = iVar9 + 1;
    iVar8 = iVar8 + 0x30;
  } while (iVar9 < 0x51);
  iVar9 = 0;
  iVar8 = -1;
  cVar5 = -1;
  do {
    cVar2 = *(char *)(iVar7 + iVar9);
    iVar10 = iVar8;
    cVar6 = cVar5;
    if (-1 < cVar2) {
      iVar10 = iVar9;
      cVar6 = cVar2;
      if (((cVar5 == '\0') && (iVar8 != 0)) && (iVar8 < 0x4d)) {
        if (0x4c < iVar9) {
          iVar10 = iVar8;
          cVar6 = cVar5;
          if (iVar9 < 0x51) goto LAB_021795fc;
        }
        iVar10 = iVar9;
        cVar6 = cVar2;
      }
    }
LAB_021795fc:
    iVar9 = iVar9 + 1;
    iVar8 = iVar10;
    cVar5 = cVar6;
    if (0x50 < iVar9) {
      if (iVar10 < 0) {
        iVar10 = 0;
      }
      iVar8 = FUN_0201a9ec(iVar7);
      if (iVar8 == 0) {
        FUN_0201a958(iVar7,1);
      }
      return iVar10;
    }
  } while( true );
}

