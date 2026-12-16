
/* JUS-CLASS ALDrawLinkImp_021d2e58_Derived_021d334c::vfunc_24 [class-virtual] slot 24 of vtable
   021d334c (own slot, not inherited) */

void ALDrawLinkImp_021d2e58_Derived_021d334c::vfunc_24(int *param_1)

{
  ushort uVar1;
  int iVar2;
  bool bVar3;
  
  iVar2 = (**(code **)(*param_1 + 0x128))();
  bVar3 = iVar2 != 0;
  uVar1 = (**(code **)(*param_1 + 0x128))();
  if (((uVar1 & *(ushort *)(param_1 + 0x2f)) != 0) ||
     (uVar1 = (**(code **)(*param_1 + 0x128))(), (~uVar1 & *(ushort *)((int)param_1 + 0xbe)) != 0))
  {
    bVar3 = false;
  }
  (**(code **)(*param_1 + 0xd8))(param_1,bVar3);
  return;
}

