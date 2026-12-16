
/* JUS-CLASS ALTextImp::vfunc_07 [class-virtual] slot 7 of vtable 021d46e8 (own slot, not inherited)
    */

void ALTextImp::vfunc_07(int param_1,undefined4 param_2,undefined4 param_3,undefined4 param_4)

{
  int iVar1;
  undefined4 uVar2;
  int *piVar3;
  undefined4 uVar4;
  int iVar5;
  undefined4 uVar6;
  uint uVar7;
  undefined4 uStack_90;
  undefined4 uStack_8c;
  undefined4 uStack_88;
  undefined4 uStack_84;
  undefined4 uStack_80;
  undefined4 uStack_7c;
  undefined4 uStack_78;
  undefined4 uStack_74;
  undefined4 uStack_70;
  undefined4 uStack_6c;
  undefined4 uStack_68;
  undefined4 uStack_64;
  undefined1 auStack_60 [24];
  undefined1 auStack_48 [24];
  undefined1 auStack_30 [24];
  undefined4 uStack_18;
  
  iVar5 = *(int *)(param_1 + 0x5c);
  if (iVar5 != 0) {
    uStack_18 = param_4;
    if (((*(int *)(param_1 + 0x4c) == 0) ||
        (uVar7 = *(uint *)(*(int *)(*(int *)(param_1 + 0x4c) + 4) + 4), iVar1 = FUN_021c7448(),
        uVar7 < (uint)(iVar5 * iVar1))) ||
       ((*(char *)(param_1 + 0x110) != '\0' &&
        (((*(char *)(param_1 + 0x10e) != '\0' || (*(char *)(param_1 + 0x10f) != '\0')) &&
         (*(int *)(param_1 + 0x50) == 0)))))) {
      if (*(uint *)(param_1 + 0x108) < *(uint *)(param_1 + 0x5c)) {
        *(uint *)(param_1 + 0x108) = *(uint *)(param_1 + 0x5c) << 1;
      }
      if (*(int *)(param_1 + 0x4c) == 0) {
        iVar5 = FUN_021c7448(param_1);
        uVar2 = (**(code **)(**(int **)(param_1 + 0x54) + 0x18))();
        uVar2 = FUN_020391e0(iVar5 * *(int *)(param_1 + 0x108),1,uVar2,0,0,0);
        *(undefined4 *)(param_1 + 0x4c) = uVar2;
      }
      else {
        iVar5 = FUN_021c7448(param_1);
        piVar3 = *(int **)(*(int *)(param_1 + 0x4c) + 4);
        (**(code **)(*piVar3 + 0x44))(piVar3,iVar5 * *(int *)(param_1 + 0x108));
      }
      if ((*(char *)(param_1 + 0x110) != '\0') &&
         ((*(char *)(param_1 + 0x10e) != '\0' || (*(char *)(param_1 + 0x10f) != '\0')))) {
        if (*(int *)(param_1 + 0x50) == 0) {
          iVar5 = FUN_021c7448(param_1);
          uVar2 = (**(code **)(**(int **)(param_1 + 0x54) + 0x18))();
          uVar2 = FUN_020391e0(iVar5 * *(int *)(param_1 + 0x108),1,uVar2,0,0,0);
          *(undefined4 *)(param_1 + 0x50) = uVar2;
        }
        else {
          iVar5 = FUN_021c7448(param_1);
          piVar3 = *(int **)(*(int *)(param_1 + 0x50) + 4);
          (**(code **)(*piVar3 + 0x44))(piVar3,iVar5 * *(int *)(param_1 + 0x108));
        }
      }
    }
    if (((*(char *)(param_1 + 0x110) == '\0') ||
        ((*(char *)(param_1 + 0x10e) == '\0' && (*(char *)(param_1 + 0x10f) == '\0')))) &&
       (*(int *)(param_1 + 0x50) != 0)) {
      FUN_02039230();
      *(undefined4 *)(param_1 + 0x50) = 0;
    }
    (**(code **)(**(int **)(param_1 + 0x54) + 0x38))();
    iVar1 = *(int *)(param_1 + 0x20);
    iVar5 = (**(code **)(**(int **)(param_1 + 0x54) + 0x18))();
    if (iVar1 != iVar5) {
      uVar2 = (**(code **)(**(int **)(param_1 + 0x54) + 0x18))();
      FUN_020196c4(param_1 + 0x14,uVar2,0);
    }
    (**(code **)(*(int *)(param_1 + 0x14) + 0x3c))((int *)(param_1 + 0x14),param_1 + 0x3c);
    if ((*(char *)(param_1 + 0x10d) == '\0') &&
       ((((piVar3 = (int *)FUN_021c7460(param_1 + 0x14), *piVar3 != *(int *)(param_1 + 0x154) ||
          (piVar3[1] != *(int *)(param_1 + 0x158))) || (piVar3[2] != *(int *)(param_1 + 0x15c))) ||
        (piVar3[3] != *(int *)(param_1 + 0x160))))) {
      *(undefined1 *)(param_1 + 0x10d) = 1;
    }
    uVar2 = FUN_021c7460(param_1 + 0x14);
    FUN_021c61c8(param_1 + 0x154,uVar2);
    if (*(char *)(param_1 + 0x10d) != '\0') {
      if (*(int *)(param_1 + 0x50) == 0) {
        if (*(char *)(param_1 + 0x110) == '\0') {
          uVar6 = *(undefined4 *)(*(int *)(param_1 + 0x4c) + 4);
          uVar2 = FUN_021c7460(param_1 + 0x14);
          uVar4 = FUN_021c7460(param_1 + 0x14);
          FUN_021c6bbc(param_1,uVar6,uVar2,uVar4);
        }
        else {
          FUN_021c6bbc(param_1,*(undefined4 *)(*(int *)(param_1 + 0x4c) + 4),param_1 + 0x114,
                       param_1 + 0x124);
        }
      }
      else {
        FUN_021c6bbc(param_1,*(undefined4 *)(*(int *)(param_1 + 0x50) + 4),param_1 + 0x114,
                     param_1 + 0x124);
        uVar6 = *(undefined4 *)(*(int *)(param_1 + 0x4c) + 4);
        uVar2 = FUN_021c7460(param_1 + 0x14);
        uVar4 = FUN_021c7460(param_1 + 0x14);
        FUN_021c6bbc(param_1,uVar6,uVar2,uVar4);
      }
      *(undefined1 *)(param_1 + 0x10d) = 0;
    }
    uVar2 = (**(code **)(**(int **)(*(int *)(param_1 + 0x38) + 0x50) + 0x4c))();
    if (*(char *)(param_1 + 0x10e) != '\0') {
      FUN_02019ebc(auStack_30);
      FUN_0201a160(auStack_30,uVar2,param_1 + 0x164);
      piVar3 = *(int **)(*(int *)(param_1 + 0x4c) + 4);
      (**(code **)(*piVar3 + 0x38))(piVar3,auStack_30);
      piVar3 = *(int **)(*(int *)(param_1 + 0x4c) + 4);
      (**(code **)(*piVar3 + 0x40))(piVar3,param_1 + 0x134);
      iVar5 = *(int *)(param_1 + 0x4c);
      uVar4 = (**(code **)(**(int **)(iVar5 + 4) + 0x78))();
      piVar3 = *(int **)(iVar5 + 4);
      (**(code **)(*piVar3 + 0x1c))(piVar3,uVar4);
    }
    if ((*(char *)(param_1 + 0x10f) != '\0') && (0 < *(int *)(param_1 + 0x16c))) {
      uVar7 = 0;
      do {
        FUN_02019ebc(auStack_48);
        FUN_021c75d8(&uStack_78,uVar7 * 0x2000);
        uStack_74 = uStack_78;
        FUN_021c6b44(&uStack_74,param_1 + 0x16c);
        FUN_021c753c(&uStack_70,uVar7 * 0x2000);
        uStack_6c = uStack_70;
        FUN_021c6b44(&uStack_6c,param_1 + 0x16c);
        uStack_68 = uStack_6c;
        uStack_64 = uStack_74;
        FUN_0201a160(auStack_48,uVar2,&uStack_68);
        piVar3 = *(int **)(*(int *)(param_1 + 0x4c) + 4);
        (**(code **)(*piVar3 + 0x38))(piVar3,auStack_48);
        piVar3 = *(int **)(*(int *)(param_1 + 0x4c) + 4);
        (**(code **)(*piVar3 + 0x40))(piVar3,param_1 + 0x144);
        iVar5 = *(int *)(param_1 + 0x4c);
        uVar4 = (**(code **)(**(int **)(iVar5 + 4) + 0x78))();
        piVar3 = *(int **)(iVar5 + 4);
        (**(code **)(*piVar3 + 0x1c))(piVar3,uVar4);
        uVar7 = uVar7 + 1;
      } while (uVar7 < 8);
    }
    if (*(int *)(param_1 + 0x50) == 0) {
      piVar3 = *(int **)(*(int *)(param_1 + 0x4c) + 4);
      (**(code **)(*piVar3 + 0x38))(piVar3,uVar2);
      if (*(char *)(param_1 + 0x110) == '\0') {
        piVar3 = *(int **)(*(int *)(param_1 + 0x4c) + 4);
        (**(code **)(*piVar3 + 0x40))(piVar3,param_1 + 0x114);
      }
      else {
        uVar4 = FUN_021c7460(param_1 + 0x14);
        piVar3 = *(int **)(*(int *)(param_1 + 0x4c) + 4);
        (**(code **)(*piVar3 + 0x40))(piVar3,uVar4);
      }
      iVar5 = *(int *)(param_1 + 0x4c);
      uVar4 = (**(code **)(**(int **)(iVar5 + 4) + 0x78))();
      piVar3 = *(int **)(iVar5 + 4);
      (**(code **)(*piVar3 + 0x1c))(piVar3,uVar4);
    }
    else {
      piVar3 = *(int **)(*(int *)(param_1 + 0x50) + 4);
      (**(code **)(*piVar3 + 0x38))(piVar3,uVar2);
      uVar4 = FUN_021c7460(param_1 + 0x14);
      piVar3 = *(int **)(*(int *)(param_1 + 0x50) + 4);
      (**(code **)(*piVar3 + 0x40))(piVar3,uVar4);
      iVar5 = *(int *)(param_1 + 0x50);
      uVar4 = (**(code **)(**(int **)(iVar5 + 4) + 0x78))();
      piVar3 = *(int **)(iVar5 + 4);
      (**(code **)(*piVar3 + 0x1c))(piVar3,uVar4);
    }
    if ((*(char *)(param_1 + 0x10f) != '\0') && (*(int *)(param_1 + 0x16c) < 0)) {
      uVar7 = 0;
      do {
        FUN_02019ebc(auStack_60);
        FUN_021c75d8(&uStack_90,uVar7 * 0x2000);
        uStack_8c = uStack_90;
        FUN_021c6b44(&uStack_8c,param_1 + 0x16c);
        FUN_021c753c(&uStack_88,uVar7 * 0x2000);
        uStack_84 = uStack_88;
        FUN_021c6b44(&uStack_84,param_1 + 0x16c);
        uStack_80 = uStack_84;
        uStack_7c = uStack_8c;
        FUN_0201a160(auStack_60,uVar2,&uStack_80);
        piVar3 = *(int **)(*(int *)(param_1 + 0x4c) + 4);
        (**(code **)(*piVar3 + 0x38))(piVar3,auStack_60);
        piVar3 = *(int **)(*(int *)(param_1 + 0x4c) + 4);
        (**(code **)(*piVar3 + 0x40))(piVar3,param_1 + 0x144);
        iVar5 = *(int *)(param_1 + 0x4c);
        uVar4 = (**(code **)(**(int **)(iVar5 + 4) + 0x78))();
        piVar3 = *(int **)(iVar5 + 4);
        (**(code **)(*piVar3 + 0x1c))(piVar3,uVar4);
        uVar7 = uVar7 + 1;
      } while (uVar7 < 8);
    }
    ALWidgetImp_020958dc::vfunc_07(param_1);
  }
  return;
}

