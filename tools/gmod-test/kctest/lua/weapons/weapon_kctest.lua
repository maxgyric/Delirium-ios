AddCSLuaFile()
SWEP.PrintName="KC test" SWEP.Category="Test" SWEP.Spawnable=true SWEP.Base="weapon_base"
SWEP.ViewModel="models/weapons/Sniper/c_sniper.mdl" SWEP.WorldModel="models/weapons/Sniper/w_sniper.mdl" SWEP.UseHands=true SWEP.HoldType="ar2"
SWEP.Primary.ClipSize=-1 SWEP.Primary.Automatic=true SWEP.Primary.Ammo="none" SWEP.Primary.Damage=20 SWEP.Primary.Delay=0.1
SWEP.Secondary.ClipSize=-1 SWEP.Secondary.Automatic=false SWEP.Secondary.Ammo="none"
function SWEP:PrimaryAttack()
  self:SetNextPrimaryFire(CurTime()+0.1)
  local o=self.Owner
  self:EmitSound("weapons/ar2/fire1.wav")
  o:FireBullets({Num=1,Src=o:GetShootPos(),Dir=o:GetAimVector(),Spread=Vector(0,0,0),Tracer=1,TracerName="kc_rainbow",Damage=20,Callback=function(a,tr,d) print("CALLBACK at",CurTime(),tr.Entity) end})
end
function SWEP:SecondaryAttack()
  self:SetNextSecondaryFire(CurTime()+1)
  if CLIENT then return end
  local e=ents.Create("kc_ball") local o=self.Owner
  e:SetPos(o:GetShootPos()+o:GetAimVector()*20) e:SetAngles(o:EyeAngles()) e:SetOwner(o) e:Spawn() e:Activate()
  local p=e:GetPhysicsObject() if IsValid(p) then p:EnableGravity(false) p:SetVelocity(o:GetAimVector()*1500) end
end
