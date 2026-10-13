using System;
namespace SidneyHarbor
{
    public static class HarborConversation
    {
        static readonly string[] Hobbies={"sewing","gardening","boats","books","coffee","music"};
        static int Index(string name){int n=0;foreach(char c in name)n+=c;return n%6;}
        public static string Hobby(string name)=>name=="Nora"?"picnics and gardening":Hobbies[Index(name)];
        public static string Greeting(string name,int day,int warmth)
        {
            if(name=="Nora")return warmth>=30?"There you are! I saved you a place beside the fountain. Have you had a nice walk?":"Hello! I’m Nora. I’m putting together a little picnic for the neighbours. You’re very welcome to join us.";
            string[] lines={"I’m choosing colours for my next quilt. The harbour changes them every time I look.","Have you seen the baskets along the seawall? I helped plant some of those pink flowers.","A little breeze, a few boats, and nowhere urgent to be. That’s a good morning.","I came out for one book. I’m trying very hard to keep it to one book.","I was just going to get a coffee. You could come along sometime.","I’m hoping someone starts a little dance by the bandshell today."};
            return (warmth>=30?"Good to see you again! ":warmth>=10?"Oh, hello again. ":"Hi, I’m "+name+". ")+lines[(Index(name)+day-1)%6];
        }
        public static string Reply(string name,string input,int day)
        {
            string t=input.ToLowerInvariant();int i=Index(name);
            if(t.Contains("hello")||t.Contains("hi ")||t=="hi"||t.Contains("hey"))return "Hi! I’m glad you stopped. How is your cottage coming along?";
            if(t.Contains("thank"))return "You’re welcome. It’s nice having you here.";
            if(t.Contains("sew")||t.Contains("quilt")||t.Contains("craft"))return new[]{"Needle & Thread keeps the linen beside the back counter. I like the sea-glass fabric best.","The sewing club has pattern games and a cabinet full of notions. I’m getting better at remembering the pairs.","The reading room is collecting quilts. Pick up a commission on the quay, then use the sewing table at home."}[i%3];
            if(t.Contains("flower")||t.Contains("garden"))return "Bloom on Beacon lets you arrange bouquets. Bring one to a neighbour; a small gift can turn an ordinary day around.";
            if(t.Contains("coffee")||t.Contains("café")||t.Contains("cafe")||t.Contains("work"))return "Beacon Bakery could use a hand with coffee orders. Read the card carefully: milk before the finishing touch. The regulars are patient.";
            if(t.Contains("fish")||t.Contains("boat")||t.Contains("sea")||t.Contains("water"))return "The little pier is a lovely place to fish. Keep the line steady, and let the fish swim away afterwards. Look for the blue market cottage from there.";
            if(t.Contains("town")||t.Contains("sidney")||t.Contains("where")||t.Contains("place"))return "Follow the brick path along the sea. There’s a blue wharf, flowers, and the music lawn. Five postcard stands will help you find your way.";
            if(t.Contains("home")||t.Contains("house")||t.Contains("decor"))return "Woods & Co. has furniture you can try at home. Press H inside your cottage to place it, and C to choose wall colours and your outfit.";
            if(t.Contains("day")||t.Contains("plan")||t.Contains("hobby")||t.Contains("like"))return new[]{"I promised myself a quiet afternoon at the sewing club, then a walk to the water.","I’m checking the flowers, and later I’ll find a sunny bench. It’s a very full schedule, obviously.","I’m counting sailboats. I keep losing track when someone comes over for a chat.","A book, a warm drink, and a seat where I can see the sea. That’s my plan.","I’m deciding between tea and coffee. This has become the important decision of my day.","A little music, maybe a little dancing. You don’t have to be good at it to enjoy it."}[(i+day)%6];
            if(t.Contains("bye"))return "See you along the seawall. Take your time out there.";
            return "You’ve given me something to think about. Ask me about the town, a hobby, or what I’m doing today — those I can talk about for ages.";
        }
        public static string Topic(string text)
        {
            string t=text.ToLowerInvariant();foreach(string key in new[]{"sew","quilt","craft","flower","garden","coffee","cafe","fish","boat","town","home","day","hobby"})if(t.Contains(key))return key;
            return "conversation";
        }
    }
}
