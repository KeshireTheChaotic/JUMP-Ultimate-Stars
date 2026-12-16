
/* JUS-CLASS ALTextImp::vfunc_26 [class-virtual] slot 26 of vtable 021d46e8 (own slot, not
   inherited) */

void ALTextImp::vfunc_26(int *param_1,byte *param_2,undefined4 param_3,undefined4 param_4)

{
  byte bVar1;
  int iVar2;
  undefined4 uStack_18;
  
  uStack_18 = param_4;
  if (param_1[0x3e] == 1) {
    iVar2 = (**(code **)(*param_1 + 0x94))();
    (**(code **)(*param_1 + 0x80))(param_1,param_1[0x3f] - iVar2,(int)(short)param_1[0x41]);
  }
  else if (param_1[0x3e] == 2) {
    iVar2 = (**(code **)(*param_1 + 0x94))();
    (**(code **)(*param_1 + 0x80))
              (param_1,(uint)(param_1[0x3f] - iVar2) >> 1,(int)*(short *)((int)param_1 + 0x106));
  }
  while (bVar1 = *param_2, bVar1 != 0) {
    if (((bVar1 < 0x80) || (0x9f < bVar1)) && (bVar1 < 0xe0)) {
      if (bVar1 == 10) {
        uStack_18 = 0x1000;
        (**(code **)(*param_1 + 0x74))(param_1,&uStack_18);
        param_2 = param_2 + 1;
      }
      else {
        bVar1 = *param_2;
        param_2 = param_2 + 1;
        (**(code **)(*param_1 + 100))(param_1,bVar1);
      }
    }
    else {
      (**(code **)(*param_1 + 100))(param_1,CONCAT11(bVar1,param_2[1]));
      param_2 = param_2 + 2;
    }
  }
  return;
}

