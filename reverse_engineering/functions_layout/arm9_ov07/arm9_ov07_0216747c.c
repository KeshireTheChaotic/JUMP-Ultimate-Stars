
undefined4 FUN_0216747c(int *param_1)

{
  undefined4 *puVar1;
  int iVar2;
  int iVar3;
  undefined4 uVar4;
  uint uVar5;
  
  if (*param_1 == 0) {
    iVar2 = 0;
  }
  else {
    iVar2 = func_0x021bacf4();
  }
  if ((iVar2 != 0) && (iVar2 = FUN_02167a48(*param_1), iVar2 == 0)) {
    puVar1 = puRam0216771c;
    if (*param_1 != 0) {
      func_0x021bace0();
      puVar1 = puRam0216771c;
    }
    while (iVar2 = FUN_02167a48(*param_1), iVar2 == 0) {
      (*(code *)*puVar1)();
    }
  }
  func_0x0219a9cc();
  func_0x0219a9e8();
  func_0x0219a9b0();
  puVar1 = puRam0216771c;
  if (*param_1 == 0) {
    while (*param_1 == 0) {
      (*(code *)*puVar1)();
    }
  }
  func_0x02167288();
  iVar2 = func_0x0219aa04();
  func_0x021672a0(*param_1);
  FUN_0207342c(0x78,0xb);
  if (iVar2 == -1) {
    iVar2 = func_0x0219a974();
    if (iVar2 == 0) {
      func_0x0219a9e8();
      iVar2 = func_0x0219a9cc();
      iVar3 = *param_1;
      puVar1 = puRam0216771c;
      if (iVar2 == 6 || iVar2 == 7) {
        if (iVar3 != 0) {
          func_0x021bac28(iVar3,0x23,0xffffffff,0,0,0,0,0);
          puVar1 = puRam0216771c;
        }
      }
      else if (iVar3 != 0) {
        func_0x021bac28(iVar3,0x22,0xffffffff,0,0,0,0,0);
        puVar1 = puRam0216771c;
      }
    }
    else {
      iVar2 = func_0x0219a9b0();
      if ((iVar2 == 1) || (iVar2 != 3)) {
        func_0x0219a9e8();
        puVar1 = puRam0216771c;
        if (*param_1 != 0) {
          func_0x021bac28(*param_1,0x22,0xffffffff,0,0,0,0,0);
          puVar1 = puRam0216771c;
        }
      }
      else {
        puVar1 = puRam0216771c;
        if (*param_1 != 0) {
          func_0x021bac28(*param_1,0x4f,0,0,0,0,0,0);
          puVar1 = puRam0216771c;
        }
      }
    }
  }
  else {
    func_0x0219a9e8();
    iVar3 = func_0x0219a9e8();
    puVar1 = puRam0216771c;
    if (*param_1 != 0) {
      func_0x021bac28(*param_1,iVar2 + 0x15,-iVar3,0,0,0,0,0);
      puVar1 = puRam0216771c;
    }
  }
  while (iVar2 = FUN_02167a48(*param_1), iVar2 == 0) {
    (*(code *)*puVar1)();
  }
  iVar2 = func_0x02167288();
  if (iVar2 == 0) {
    func_0x02167344();
    if (*(char *)((int)param_1 + 9) == '\x01') {
      uVar4 = 1;
    }
    else {
      iVar2 = func_0x02167234(*(char *)((int)param_1 + 9));
      if (iVar2 == 0) {
        uVar4 = 1;
      }
      else {
        uVar4 = 0;
      }
    }
  }
  else {
    if (*param_1 != 0) {
      func_0x021bac28(*param_1,0x45,0,0,0,0,0,0);
    }
    puVar1 = puRam0216771c;
    uVar5 = 0;
    do {
      (*(code *)*puVar1)();
      uVar5 = uVar5 + 1;
    } while (uVar5 < 0x14);
    FUN_0206dd40();
    uVar4 = 1;
  }
  return uVar4;
}

