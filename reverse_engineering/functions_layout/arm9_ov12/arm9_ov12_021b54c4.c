
/* JUS-CLASS ALWidgetBaseImp::vfunc_24 [class-virtual] slot 24 of vtable 021d3498 (own slot, not
   inherited) */

void ALWidgetBaseImp::vfunc_24
               (int *param_1,undefined4 param_2,undefined4 param_3,undefined4 param_4)

{
  bool bVar1;
  int iVar2;
  int *piVar3;
  uint uVar4;
  uint uVar5;
  
  ALDrawLinkImp_021d2e58::vfunc_24();
  if ((((param_1[0x24] & 4U) == 4) &&
      (iVar2 = (**(code **)(*(int *)param_1[0x1a] + 0xa8))(), iVar2 == 0)) &&
     (iVar2 = (**(code **)(*(int *)param_1[0x1a] + 0x68))(), iVar2 != 0)) {
    (**(code **)(*param_1 + 0x130))();
    (**(code **)(*param_1 + 0x14c))(param_1,4,0x14c,*(code **)(*param_1 + 0x14c),param_4);
  }
  if ((((param_1[0x24] & 0x10U) == 0x10) &&
      (iVar2 = (**(code **)(*(int *)param_1[0x1a] + 0xa8))(), iVar2 == 0)) &&
     (iVar2 = (**(code **)(*(int *)param_1[0x1a] + 0x68))(), iVar2 != 0)) {
    (**(code **)(*param_1 + 0x14c))(param_1,0x10);
    if (((((int *)param_1[0x27])[0x24] & 1U) == 1) &&
       ((iVar2 = (**(code **)(*(int *)param_1[0x27] + 0x17c))(), iVar2 == 0 ||
        (piVar3 = (int *)(**(code **)(*(int *)param_1[0x27] + 0x17c))(), piVar3 == param_1)))) {
      (**(code **)(*param_1 + 0x148))(param_1,1);
    }
    if (((*(uint *)(param_1[0x27] + 0x90) & 0x10) == 0x10) &&
       (iVar2 = (**(code **)(**(int **)(param_1[0x27] + 0x68) + 0x68))(), iVar2 != 0)) {
      uVar4 = (**(code **)(*(int *)param_1[0x27] + 0x16c))();
      bVar1 = false;
      for (uVar5 = 0; uVar5 < uVar4; uVar5 = uVar5 + 1) {
        iVar2 = (**(code **)(*(int *)param_1[0x27] + 0x170))((int *)param_1[0x27],uVar5);
        if ((*(uint *)(iVar2 + 0x90) & 0x10) == 0x10) {
          bVar1 = true;
          break;
        }
      }
      if (!bVar1) {
        (**(code **)(*(int *)param_1[0x27] + 0x14c))((int *)param_1[0x27],0x10);
      }
    }
  }
  if ((((param_1[0x24] & 0x20U) == 0x20) &&
      (iVar2 = (**(code **)(*(int *)param_1[0x1a] + 0xa8))(), iVar2 == 0)) &&
     (iVar2 = (**(code **)(*(int *)param_1[0x1a] + 0x68))(), iVar2 != 0)) {
    (**(code **)(*param_1 + 0x14c))(param_1,0x20);
    if (((*(uint *)(param_1[0x27] + 0x90) & 0x20) == 0x20) &&
       (iVar2 = (**(code **)(**(int **)(param_1[0x27] + 0x68) + 0x68))(), iVar2 != 0)) {
      uVar4 = (**(code **)(*(int *)param_1[0x27] + 0x16c))();
      bVar1 = false;
      for (uVar5 = 0; uVar5 < uVar4; uVar5 = uVar5 + 1) {
        iVar2 = (**(code **)(*(int *)param_1[0x27] + 0x170))((int *)param_1[0x27],uVar5);
        if ((*(uint *)(iVar2 + 0x90) & 0x20) == 0x20) {
          bVar1 = true;
          break;
        }
      }
      if (!bVar1) {
        (**(code **)(*(int *)param_1[0x27] + 0x14c))((int *)param_1[0x27],0x20);
      }
    }
  }
  if ((((char)param_1[0x2c] != '\0') && (iVar2 = (**(code **)(*param_1 + 0x154))(), iVar2 != 0)) &&
     (iVar2 = (**(code **)(*param_1 + 0x154))(), *(int **)(iVar2 + 0x98) == param_1)) {
    (**(code **)(*param_1 + 0x168))(param_1,0);
    *(undefined1 *)(param_1 + 0x2c) = 0;
  }
  if ((param_1[0x27] != 0) && (iVar2 = FUN_021b712c(param_1), iVar2 == 0)) {
    for (uVar4 = 0; uVar4 < (uint)param_1[0x31]; uVar4 = uVar4 + 1) {
      iVar2 = FUN_021b5888();
      if (iVar2 != 0) {
        if (*(char *)((int)param_1 + 0xa5) == '\0') {
LAB_021b577c:
          if (*(char *)((int)param_1 + 0xa5) == '\0') {
            piVar3 = (int *)FUN_021b5888();
            iVar2 = *piVar3;
            uVar5 = *(uint *)(param_1[0x30] + uVar4 * 4);
            if (uVar5 == (*(uint *)(iVar2 + *(int *)(iVar2 + 0x70) * 4 + 0x18) &
                          ~*(uint *)(iVar2 + *(int *)(iVar2 + 0x74) * 4 + 0x18) & uVar5))
            goto LAB_021b57b0;
          }
        }
        else {
          piVar3 = (int *)FUN_021b5888();
          iVar2 = *piVar3;
          uVar5 = *(uint *)(param_1[0x30] + uVar4 * 4);
          if (uVar5 != ((*(uint *)(iVar2 + 0x28) |
                        ~*(uint *)(iVar2 + *(int *)(iVar2 + 0x74) * 4 + 0x18) &
                        *(uint *)(iVar2 + *(int *)(iVar2 + 0x70) * 4 + 0x18)) & uVar5))
          goto LAB_021b577c;
LAB_021b57b0:
          if (((param_1[0x24] & 8U) != 8) && ((char)param_1[0x2a] == '\0')) {
            if ((*(char *)((int)param_1 + 0xaa) == '\0') && ((param_1[0x24] & 1U) != 1)) {
              FUN_021b7714(param_1,uVar5);
              (**(code **)(*param_1 + 0x148))(param_1,1);
              piVar3 = (int *)param_1[0x27];
              if (((piVar3[0x24] & 8U) != 8) && ((piVar3[0x24] & 1U) != 1)) {
                (**(code **)(*piVar3 + 0x148))(piVar3,1);
              }
            }
            else {
              if (*(char *)((int)param_1 + 0xab) != '\0') {
                (**(code **)(*param_1 + 0x148))(param_1,1);
                piVar3 = (int *)param_1[0x27];
                if (((piVar3[0x24] & 8U) != 8) && ((piVar3[0x24] & 1U) != 1)) {
                  (**(code **)(*piVar3 + 0x148))(piVar3,1);
                }
              }
              iVar2 = (**(code **)(*param_1 + 0x15c))();
              if (iVar2 != 0) {
                FUN_021b7714(param_1,*(undefined4 *)(param_1[0x30] + uVar4 * 4));
              }
            }
          }
        }
      }
    }
  }
  return;
}

