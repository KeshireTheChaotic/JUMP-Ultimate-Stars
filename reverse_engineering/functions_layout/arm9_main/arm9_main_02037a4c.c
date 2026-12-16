
/* JUS-CLASS jus_Class_0209b410::vfunc_32 [class-virtual] slot 32 of vtable 0209b410 (own slot, not
   inherited) */

void jus_Class_0209b410::vfunc_32
               (int *param_1,undefined4 param_2,undefined4 param_3,undefined4 param_4,
               undefined4 param_5)

{
  uint uVar1;
  uint uVar2;
  
  for (uVar1 = 0; uVar1 < (uint)param_1[0x1c]; uVar1 = uVar1 + 1) {
    for (uVar2 = 0; uVar2 < (uint)param_1[0x1b]; uVar2 = uVar2 + 1) {
      (**(code **)(*param_1 + 0x60))(param_1,uVar2,uVar1,param_2,param_3,param_4,param_5);
    }
  }
  return;
}

